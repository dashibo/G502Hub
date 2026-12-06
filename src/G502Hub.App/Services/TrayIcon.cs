using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using G502Hub.App.ViewModels;

namespace G502Hub.App.Services;

/// <summary>The notification-area icon: open, switch profile, live effect, quit.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly MainViewModel _vm;
    private readonly Action _show, _exit;
    private bool _hintShown;

    public TrayIcon(MainViewModel vm, Action show, Action exit)
    {
        _vm = vm;
        _show = show;
        _exit = exit;
        _icon = new NotifyIcon
        {
            Icon = CreateIcon(),
            Text = "G502 Hub",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _show(); };
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        vm.PropertyChanged += OnVmChanged;
        G502Hub.Core.Localization.Loc.Changed += UpdateText;
        UpdateText();
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.ProfileChip) or nameof(MainViewModel.DpiChip) or nameof(MainViewModel.IsConnected))
            UpdateText();
    }

    private void UpdateText()
    {
        var text = _vm.IsConnected ? $"G502 Hub · {_vm.ProfileChip} · {_vm.DpiChip}" : "G502 Hub · " + L("Maus nicht verbunden");
        _icon.Text = text.Length > 63 ? text[..63] : text; // Windows limit
    }

    private void BuildMenu()
    {
        var menu = _icon.ContextMenuStrip!;
        menu.Items.Clear();
        menu.Items.Add(new ToolStripLabel(_vm.IsConnected ? $"{_vm.ProfileChip} · {_vm.DpiChip}" : L("Maus nicht verbunden")) { ForeColor = Color.Gray });
        menu.Items.Add(new ToolStripSeparator());
        var open = new ToolStripMenuItem(L("G502 Hub öffnen"), null, (_, _) => _show()) { Font = new Font(menu.Font, System.Drawing.FontStyle.Bold) };
        menu.Items.Add(open);

        var profiles = new ToolStripMenuItem(L("Profil wechseln")) { Enabled = _vm.IsConnected && _vm.Slots.Count > 0 };
        foreach (var slot in _vm.Slots)
        {
            var s = slot;
            profiles.DropDownItems.Add(new ToolStripMenuItem($"{s.Number}: {s.Name}", null, (_, _) => s.Activate.Execute(null))
            {
                Checked = s.IsActive,
                Enabled = s.IsValid && !s.IsActive,
            });
        }
        menu.Items.Add(profiles);

        var live = new ToolStripMenuItem(L("Live-Effekt")) { Enabled = _vm.IsConnected && _vm.CanEdit };
        foreach (var item in _vm.LiveEffects)
        {
            var it = item;
            live.DropDownItems.Add(new ToolStripMenuItem(it.Label, null, (_, _) => it.Pick.Execute(null)) { Checked = it.IsSelected, Enabled = it.IsEnabled });
        }
        live.DropDownItems.Add(new ToolStripSeparator());
        live.DropDownItems.Add(new ToolStripMenuItem(L("Aus"), null, (_, _) => _vm.LiveOffCommand.Execute(null)) { Checked = !_vm.LiveEffects.Any(l => l.IsSelected) });
        menu.Items.Add(live);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(L("Beenden"), null, (_, _) => _exit()));
    }

    /// <summary>Tell the user once per session where the app went when the window was closed.</summary>
    public void ShowHiddenHint()
    {
        if (_hintShown) return;
        _hintShown = true;
        _icon.ShowBalloonTip(4000, L("G502 Hub läuft weiter"),
            L("Live-Effekte und Einblendungen bleiben aktiv. Öffnen per Klick aufs Symbol, Beenden per Rechtsklick."), ToolTipIcon.Info);
    }

    /// <summary>A small drawn mouse (own artwork) in the accent colour.</summary>
    private static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var body = new GraphicsPath();
            body.AddArc(7, 2, 18, 16, 180, 180);
            body.AddLine(25, 10, 25, 20);
            body.AddArc(7, 13, 18, 17, 0, 180);
            body.CloseFigure();
            using var fill = new SolidBrush(Color.FromArgb(30, 33, 38));
            using var pen = new Pen(Color.FromArgb(0x14, 0xB4, 0xFF), 2.4f);
            g.FillPath(fill, body);
            g.DrawPath(pen, body);
            g.DrawLine(pen, 16, 3, 16, 11);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _vm.PropertyChanged -= OnVmChanged;
        G502Hub.Core.Localization.Loc.Changed -= UpdateText;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
