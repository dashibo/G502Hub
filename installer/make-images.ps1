# Renders the bitmaps the installer shows (Windows PowerShell 5.1, WPF). Run again after changing
# the app icon or the Ko-fi cup:   powershell -File installer\make-images.ps1
#   wizard.bmp / wizard@2x.bmp   left picture on the welcome and finish pages (164 × 314, 328 × 628)
#   small.bmp / small@2x.bmp     top right on the other pages (55 × 55, 110 × 110)
#   kofi.png                     the Ko-fi cup next to the support button (64 × 64, shown at 32 × 32, transparent)
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$here = $PSScriptRoot
$ico = Join-Path (Split-Path $here -Parent) "src\G502Hub.App\app.ico"

$bg      = [System.Windows.Media.Color]::FromRgb(0x0E, 0x0F, 0x12)   # app background
$panel   = [System.Windows.Media.Color]::FromRgb(0x16, 0x18, 0x1C)
$accent  = [System.Windows.Media.Color]::FromRgb(0x14, 0xB4, 0xFF)
$text    = [System.Windows.Media.Color]::FromRgb(0xE9, 0xEA, 0xEC)
$muted   = [System.Windows.Media.Color]::FromRgb(0x9A, 0xA0, 0xA9)
function Brush($c) { $b = New-Object System.Windows.Media.SolidColorBrush $c; $b.Freeze(); $b }

# the largest frame of the app icon
$decoder = [System.Windows.Media.Imaging.BitmapDecoder]::Create((New-Object Uri $ico), "None", "OnLoad")
$icon = $decoder.Frames | Sort-Object PixelWidth -Descending | Select-Object -First 1

function Save-Bmp($visual, [int]$w, [int]$h, [string]$name) {
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $w, $h, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($visual)
    # 24-bit BMP without alpha: Inno Setup shows it as it is
    $conv = New-Object System.Windows.Media.Imaging.FormatConvertedBitmap $rtb, ([System.Windows.Media.PixelFormats]::Bgr24), $null, 0
    $enc = New-Object System.Windows.Media.Imaging.BmpBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($conv))
    $fs = [System.IO.File]::Create((Join-Path $here $name)); $enc.Save($fs); $fs.Close()
    "$name  $w × $h"
}

function Text($s, $size, $color, $bold) {
    $tf = New-Object System.Windows.Media.Typeface (New-Object System.Windows.Media.FontFamily "Segoe UI"), ([System.Windows.FontStyles]::Normal),
        $(if ($bold) { [System.Windows.FontWeights]::SemiBold } else { [System.Windows.FontWeights]::Normal }), ([System.Windows.FontStretches]::Normal)
    New-Object System.Windows.Media.FormattedText $s, ([Globalization.CultureInfo]::InvariantCulture), ([System.Windows.FlowDirection]::LeftToRight), $tf, $size, (Brush $color), 1.0
}

function Wizard([double]$k, [string]$name) {
    $w = [int](164 * $k); $h = [int](314 * $k)
    $dv = New-Object System.Windows.Media.DrawingVisual; $dc = $dv.RenderOpen()
    $grad = New-Object System.Windows.Media.LinearGradientBrush $panel, $bg, 90
    $dc.DrawRectangle($grad, $null, (New-Object System.Windows.Rect 0, 0, $w, $h))
    # soft accent glow behind the icon
    $glow = New-Object System.Windows.Media.RadialGradientBrush ([System.Windows.Media.Color]::FromArgb(70, 0x14, 0xB4, 0xFF)), ([System.Windows.Media.Color]::FromArgb(0, 0x14, 0xB4, 0xFF))
    $dc.DrawEllipse($glow, $null, (New-Object System.Windows.Point ($w / 2), (118 * $k)), (80 * $k), (80 * $k))
    $s = 96 * $k
    $dc.DrawImage($icon, (New-Object System.Windows.Rect (($w - $s) / 2), (70 * $k), $s, $s))
    $t1 = Text "G502 Hub" (20 * $k) $text $true
    $dc.DrawText($t1, (New-Object System.Windows.Point (($w - $t1.Width) / 2), (190 * $k)))
    $t2 = Text "Logitech G502 HERO" (10.5 * $k) $muted $false
    $dc.DrawText($t2, (New-Object System.Windows.Point (($w - $t2.Width) / 2), (220 * $k)))
    $dc.DrawRectangle((Brush $accent), $null, (New-Object System.Windows.Rect (($w - 28 * $k) / 2), (246 * $k), (28 * $k), (2 * $k)))
    $dc.Close()
    Save-Bmp $dv $w $h $name
}

function Small([double]$k, [string]$name) {
    $w = [int](55 * $k)
    $dv = New-Object System.Windows.Media.DrawingVisual; $dc = $dv.RenderOpen()
    $dc.DrawRectangle([System.Windows.Media.Brushes]::White, $null, (New-Object System.Windows.Rect 0, 0, $w, $w))
    $dc.DrawImage($icon, (New-Object System.Windows.Rect (4 * $k), (4 * $k), (47 * $k), (47 * $k)))
    $dc.Close()
    Save-Bmp $dv $w $w $name
}

function Kofi([double]$k, [string]$name) {
    # same geometry as the cup on the app's INFO page (AboutView.xaml), on the light wizard page
    $w = [int](32 * $k)
    $dv = New-Object System.Windows.Media.DrawingVisual; $dc = $dv.RenderOpen()
    $tile = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromRgb(0xE3, 0xF5, 0xFF))
    $dc.DrawRoundedRectangle($tile, $null, (New-Object System.Windows.Rect 0, 0, $w, $w), (6 * $k), (6 * $k))
    $dc.PushTransform((New-Object System.Windows.Media.MatrixTransform ($k), 0, 0, ($k), (4 * $k), (4 * $k)))
    $pen = New-Object System.Windows.Media.Pen (Brush ([System.Windows.Media.Color]::FromRgb(0x00, 0x8F, 0xD6))), 1.8
    $pen.StartLineCap = "Round"; $pen.EndLineCap = "Round"; $pen.LineJoin = "Round"
    $cup = [System.Windows.Media.Geometry]::Parse("M4 8h12v5.5a5.5 5.5 0 0 1-5.5 5.5h-1A5.5 5.5 0 0 1 4 13.5zM16 9.5h1.5a2.75 2.75 0 0 1 0 5.5H16M8 2.8v2.2M12 2.8v2.2")
    $heart = [System.Windows.Media.Geometry]::Parse("M10 17l-2.9-2.9a1.85 1.85 0 0 1 2.9-2.3a1.85 1.85 0 0 1 2.9 2.3z")
    $dc.DrawGeometry($null, $pen, $cup)
    $dc.DrawGeometry((Brush ([System.Windows.Media.Color]::FromRgb(0xFF, 0x5E, 0x5B))), $null, $heart)
    $dc.Pop(); $dc.Close()
    $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $w, $w, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
    $fs = [System.IO.File]::Create((Join-Path $here $name)); $enc.Save($fs); $fs.Close()
    "$name  $w × $w"
}

Wizard 1 "wizard.bmp"; Wizard 2 "wizard@2x.bmp"
Small 1 "small.bmp"; Small 2 "small@2x.bmp"
Kofi 2 "kofi.png"
