using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using static G502Hub.Core.Hid.NativeMethods;

namespace G502Hub.Core.Hid;

/// <summary>What the HID++ transport needs from a HID collection (a real device or a simulation).</summary>
public interface IHidChannel : IDisposable
{
    void Write(ReadOnlySpan<byte> report);
    event Action<byte[]>? ReportReceived;
    event Action<Exception>? Disconnected;
}

/// <summary>One HID top-level collection as Windows enumerates it.</summary>
public sealed record HidDeviceInfo(
    string Path, ushort VendorId, ushort ProductId,
    ushort UsagePage, ushort Usage, int InputReportLength, int OutputReportLength);

/// <summary>
/// An open HID collection with a background read loop. Windows splits a USB HID
/// interface into one device path per top-level collection; the G502's HID++ short
/// and long reports therefore live behind two different paths.
/// </summary>
public sealed class HidDevice : IHidChannel
{
    private readonly FileStream _stream;
    private readonly SafeFileHandle _handle;

    /// <summary>Send reports with HidD_SetOutputReport (a direct control transfer) instead of WriteFile.</summary>
    public static bool UseSetOutputReport { get; set; } = Environment.GetEnvironmentVariable("G502HUB_SETOUTPUT") == "1";
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _reader;
    private readonly object _writeLock = new();

    public HidDeviceInfo Info { get; }

    /// <summary>Raised on the read thread for every input report (byte 0 = report id).</summary>
    public event Action<byte[]>? ReportReceived;

    /// <summary>Raised once when the device goes away (unplugged) or reading fails.</summary>
    public event Action<Exception>? Disconnected;

    private HidDevice(HidDeviceInfo info, SafeFileHandle handle)
    {
        Info = info;
        _handle = handle;
        _stream = new FileStream(handle, FileAccess.ReadWrite, 1, isAsync: true);
        _reader = Task.Run(ReadLoop);
    }

    public static IReadOnlyList<HidDeviceInfo> Enumerate(ushort? vendorId = null, ushort? productId = null)
    {
        var result = new List<HidDeviceInfo>();
        HidD_GetHidGuid(out var guid);
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
        try
        {
            var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref ifData); i++)
            {
                var path = GetPath(set, ref ifData);
                if (path is null) continue;
                // Cheap pre-filter on the path before opening anything
                if (vendorId is ushort v && !path.Contains($"vid_{v:x4}", StringComparison.OrdinalIgnoreCase)) continue;
                if (productId is ushort p && !path.Contains($"pid_{p:x4}", StringComparison.OrdinalIgnoreCase)) continue;
                var info = Query(path);
                if (info is null) continue;
                if (vendorId is ushort v2 && info.VendorId != v2) continue;
                if (productId is ushort p2 && info.ProductId != p2) continue;
                result.Add(info);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    private static string? GetPath(IntPtr set, ref SP_DEVICE_INTERFACE_DATA ifData)
    {
        SetupDiGetDeviceInterfaceDetail(set, ref ifData, IntPtr.Zero, 0, out int size, IntPtr.Zero);
        if (size <= 0) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 on x64, 6 on x86
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(set, ref ifData, buffer, size, out _, IntPtr.Zero)) return null;
            return Marshal.PtrToStringUni(buffer + 4);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Read attributes and caps. Opens with no access rights, which works even
    /// for collections that the system holds exclusively (mouse, keyboard).</summary>
    private static HidDeviceInfo? Query(string path)
    {
        using var handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        var attrs = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
        if (!HidD_GetAttributes(handle, ref attrs)) return null;
        if (!HidD_GetPreparsedData(handle, out var pre)) return null;
        try
        {
            var caps = new HIDP_CAPS();
            if (HidP_GetCaps(pre, ref caps) != HIDP_STATUS_SUCCESS) return null;
            return new HidDeviceInfo(path, attrs.VendorID, attrs.ProductID, caps.UsagePage, caps.Usage,
                caps.InputReportByteLength, caps.OutputReportByteLength);
        }
        finally
        {
            HidD_FreePreparsedData(pre);
        }
    }

    public static HidDevice Open(HidDeviceInfo info)
    {
        var handle = CreateFile(info.Path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new IOException($"Cannot open HID device (Win32 error {err}): {info.Path}");
        }
        return new HidDevice(info, handle);
    }

    /// <summary>Write one output report. The buffer is padded to the collection's report length.</summary>
    public void Write(ReadOnlySpan<byte> report)
    {
        var buf = new byte[Info.OutputReportLength];
        report[..Math.Min(report.Length, buf.Length)].CopyTo(buf);
        lock (_writeLock)
        {
            if (UseSetOutputReport)
            {
                if (!HidD_SetOutputReport(_handle, buf, buf.Length))
                    throw new IOException($"HidD_SetOutputReport failed (Win32 error {Marshal.GetLastWin32Error()})");
            }
            else
            {
                _stream.Write(buf, 0, buf.Length);
            }
        }
    }

    private async Task ReadLoop()
    {
        var buf = new byte[Math.Max(Info.InputReportLength, 1)];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int n = await _stream.ReadAsync(buf, _cts.Token).ConfigureAwait(false);
                if (n <= 0) throw new IOException("HID device closed");
                ReportReceived?.Invoke(buf.AsSpan(0, n).ToArray());
            }
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
        }
        catch (Exception e) when (!_cts.IsCancellationRequested)
        {
            Disconnected?.Invoke(e);
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _reader.Wait(500); } catch { /* the loop ends with the cancellation */ }
        _stream.Dispose();
        _cts.Dispose();
    }
}
