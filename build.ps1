# Builds WattWidget.exe with the C# compiler that ships with Windows. Nothing to install.
param([string]$Out = (Join-Path $PSScriptRoot 'WattWidget.exe'))
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$icon = Join-Path $root 'src\app.ico'

if (-not (Test-Path $icon)) {
    Add-Type -AssemblyName System.Drawing
    $images = foreach ($s in 16, 20, 24, 32, 48, 256) {
        $bmp = New-Object Drawing.Bitmap $s, $s
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        # A disc with a sunset horizon, like the main card of the widget.
        $rect = New-Object Drawing.RectangleF 0, 0, $s, $s
        $brush = New-Object Drawing.Drawing2D.LinearGradientBrush $rect, ([Drawing.Color]::Black), ([Drawing.Color]::Black), 90
        $blend = New-Object Drawing.Drawing2D.ColorBlend 5
        $blend.Colors = [Drawing.Color[]]@(
            [Drawing.Color]::FromArgb(92, 104, 150), [Drawing.Color]::FromArgb(176, 112, 112),
            [Drawing.Color]::FromArgb(255, 112, 40), [Drawing.Color]::FromArgb(36, 18, 14), [Drawing.Color]::FromArgb(20, 14, 14))
        $blend.Positions = [single[]]@(0, 0.35, 0.62, 0.72, 1)
        $brush.InterpolationColors = $blend
        $pad = [single]($s * 0.03)
        $g.FillEllipse($brush, $pad, $pad, [single]($s - 2 * $pad), [single]($s - 2 * $pad))
        $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(150, 255, 255, 255)), ([single][Math]::Max(1, $s / 32))
        $g.DrawEllipse($pen, $pad + $pen.Width / 2, $pad + $pen.Width / 2, $s - 2 * $pad - $pen.Width, $s - 2 * $pad - $pen.Width)
        $g.Dispose()
        $ms = New-Object IO.MemoryStream
        $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        [pscustomobject]@{ Size = $s; Bytes = $ms.ToArray() }
    }
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($icon))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($i in $images) {
        $w.Write([byte]($i.Size % 256)); $w.Write([byte]($i.Size % 256)); $w.Write([uint16]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i.Bytes.Length); $w.Write([uint32]$offset)
        $offset += $i.Bytes.Length
    }
    foreach ($i in $images) { $w.Write([byte[]]$i.Bytes) }
    $w.Close()
}

$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Xaml.dll', 'System.ServiceProcess.dll',
        'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll' | ForEach-Object { "/r:$fw\$_" }
# For the blur: descriptions of the Windows composition engine, part of Windows 10 and 11
$refs += 'System.Runtime.dll', 'System.Numerics.dll', 'System.Numerics.Vectors.dll', 'System.Runtime.WindowsRuntime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'Windows.UI', 'Windows.Foundation', 'Windows.Graphics', 'Windows.System' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\$_.winmd" }
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warn:4 `
    "/out:$Out" "/resource:$root\src\Settings.xaml,Settings.xaml" "/resource:$root\src\Styles.xaml,Styles.xaml" "/resource:$root\src\Welcome.xaml,Welcome.xaml" "/resource:$root\src\Sensor.xaml,Sensor.xaml" `
    "/resource:$root\src\pawnio\IntelMSR.bin,IntelMSR.bin" "/resource:$root\src\pawnio\AMDFamily17.bin,AMDFamily17.bin" "/win32icon:$icon" "/win32manifest:$root\src\app.manifest" $refs `
    (Get-ChildItem "$root\src\*.cs").FullName
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-Item $Out | Select-Object Name, Length, LastWriteTime
