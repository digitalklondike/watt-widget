# Limits, sensors and estimates for many kinds of hardware, with made-up data. Works on any computer.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe")
. "$PSScriptRoot\common.ps1" $Exe

# --- processors and graphics cards
function Cpu($n, $id, $lap) { $h = New-Object WattWidget.Hardware; $h.Laptop = [bool]$lap; $h.SetCpu($n, $id); $h }
$i = 'Intel64 Family 6 Model 183 Stepping 1'
# name, id, laptop, clean name, limit under load, limit at light load
$list = @(
 @('13th Gen Intel(R) Core(TM) i5-13600K', $i, 0, 'Core i5-13600K', 95, 95), @('Intel(R) Core(TM) i7-8700K CPU @ 3.70GHz', 'Intel64 Family 6 Model 158 Stepping 10', 0, 'Core i7-8700K', 95, 95),
 @('14th Gen Intel(R) Core(TM) i9-14900K', $i, 0, 'Core i9-14900K', 101, 95), @('Intel(R) Core(TM) Ultra 7 265K', 'Intel64 Family 6 Model 198 Stepping 2', 0, 'Core Ultra 7 265K', 100, 100),
 @('Intel(R) Core(TM) i7-12700H', 'Intel64 Family 6 Model 154 Stepping 3', 1, 'Core i7-12700H', 101, 95), @('Intel(R) Core(TM) Ultra 7 155H', 'Intel64 Family 6 Model 170 Stepping 4', 1, 'Core Ultra 7 155H', 111, 105),
 @('AMD Ryzen 5 3600 6-Core Processor              ', 'AMD64 Family 23 Model 113 Stepping 0', 0, 'Ryzen 5 3600', 90, 90), @('AMD Ryzen 7 5800X 8-Core Processor', 'AMD64 Family 25 Model 33 Stepping 0', 0, 'Ryzen 7 5800X', 91, 85),
 @('AMD Ryzen 5 5600X 6-Core Processor', 'AMD64 Family 25 Model 33 Stepping 0', 0, 'Ryzen 5 5600X', 96, 90), @('AMD Ryzen 7 5800X3D 8-Core Processor', 'AMD64 Family 25 Model 33 Stepping 2', 0, 'Ryzen 7 5800X3D', 91, 85),
 @('AMD Ryzen 9 7950X 16-Core Processor', 'AMD64 Family 25 Model 97 Stepping 2', 0, 'Ryzen 9 7950X', 96, 90), @('AMD Ryzen 7 7800X3D 8-Core Processor', 'AMD64 Family 25 Model 97 Stepping 2', 0, 'Ryzen 7 7800X3D', 90, 84),
 @('AMD Ryzen 7 9800X3D 8-Core Processor', 'AMD64 Family 26 Model 68 Stepping 0', 0, 'Ryzen 7 9800X3D', 96, 90), @('AMD Ryzen 7 7840HS w/ Radeon 780M Graphics', 'AMD64 Family 25 Model 116 Stepping 1', 1, 'Ryzen 7 7840HS', 106, 100),
 @('', '', 0, '', 95, 95))
foreach ($p in $list) { $h = Cpu $p[0] $p[1] $p[2]; Check "$($p[3]): alarm at $($h.CpuLimit(100)) under load, $($h.CpuLimit(10)) idle" ($h.CpuName -eq $p[3] -and $h.CpuLimit(100) -eq $p[4] -and $h.CpuLimit(10) -eq $p[5]) }
# a Ryzen 7000 at its normal 95 under load stays quiet, the same 95 at idle is an alarm
foreach ($load in 100, 10) { $h = Cpu $list[10][0] $list[10][1]; $a = New-Object WattWidget.Alerts; $cfg = New-Object WattWidget.Settings
  foreach ($k in 1..10) { $s = New-Object WattWidget.Sample; $s.CpuTemp = 95; $s.CpuLoad = $load; $s.CpuLimit = $h.CpuLimit($load); $a.Apply($s, $cfg) }; Check "7950X at 95 deg, load ${load}%: $($s.Cpu)" ("$($s.Cpu)" -eq $(if ($load -eq 100) { 'Warning' } else { 'Critical' })) }
foreach ($p in @('NVIDIA GeForce RTX 4070', 12, $true), @('AMD Radeon RX 7800 XT', 16, $true), @('AMD Radeon(TM) Graphics', 4, $false), @('Intel(R) UHD Graphics 770', 0.125, $false), @('Intel(R) Arc(TM) A770 Graphics', 16, $true)) { Check "$($p[0]): discrete $($p[2])" ([WattWidget.GraphicsAdapter]::IsDiscrete($p[0], [long]($p[1] * 1GB)) -eq $p[2]) }
# --- Core Temp and HWiNFO, with memory laid out as their documents say
function Map($name, $size, $fill) { $m = [IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew($name, $size); $v = $m.CreateViewAccessor(); & $fill $v; $v.Flush(); $m }
$ct = Map 'WattTestCT' 4740 { param($v) $v.Write(1024, [uint32]95); $v.Write(1536, [uint32]4); $v.Write(1540, [uint32]1); foreach ($k in 0..3) { $v.Write(1544 + $k * 4, [single](60 + $k)) }; $v.Write(2687, [byte]1); $v.Write(2688, [uint32]2); $v.Write(3204, [single]88) }
$s = New-Object WattWidget.Sample; $h = New-Object WattWidget.Hardware; [WattWidget.CoreTemp]::Read($s, $h, 'WattTestCT'); Check "Core Temp: $($s.CpuTemp) deg, $($s.CpuWatts) W, limit $($h.CpuMax)" ($s.CpuTemp -eq 63 -and $s.CpuWatts -eq 88 -and $h.CpuMax -eq 95)
$hm = Map 'WattTestHW' 4096 { param($v) $v.Write(0, [uint32]0x53695748); $v.Write(32, [uint32]100); $v.Write(36, [uint32]316); $v.Write(40, [uint32]3)
  $n = 0; foreach ($e in @(1, 'Core 0', 50.0), @(1, 'CPU (Tctl/Tdie)', 71.5), @(5, 'CPU Package Power', 104.0)) { $at = 100 + 316 * $n++; $v.Write($at, [uint32]$e[0]); $b = [Text.Encoding]::ASCII.GetBytes($e[1]); $v.WriteArray($at + 12, $b, 0, $b.Length); $v.Write($at + 284, [double]$e[2]) } }
$s = New-Object WattWidget.Sample; [WattWidget.HwInfo]::Read($s, 'WattTestHW'); Check "HWiNFO: $($s.CpuTemp) deg, $($s.CpuWatts) W" ($s.CpuTemp -eq 71.5 -and $s.CpuWatts -eq 104)
$s = New-Object WattWidget.Sample; [WattWidget.HwInfo]::Read($s, [WattWidget.HwInfo]::MapName); [WattWidget.CoreTemp]::Read($s, $h, 'nothing'); Check 'programs not running: no value, no error' ([double]::IsNaN($s.CpuTemp))
# --- AMD
$adl = $asm.GetType('WattWidget.Adl'); $d = [byte[]]::new(2052); foreach ($p in @(8, 64), @(19, 97), @(23, 210), @(73, 255)) { [BitConverter]::GetBytes([int]1).CopyTo($d, 4 + $p[0] * 8); [BitConverter]::GetBytes([int]$p[1]).CopyTo($d, 8 + $p[0] * 8) }
$o = [object[]]@($d.PSObject.BaseObject, 0.0, 0.0, 0.0); [void]$adl.GetMethod('Parse').Invoke($null, $o); Check "Radeon answer: $($o[1])%, $($o[2]) deg, $($o[3]) W" ($o[1] -eq 97 -and $o[2] -eq 64 -and $o[3] -eq 255)
$o = [object[]]@('Radeon RX 7800 XT', 0.0, 0.0, 0.0); [void]$adl.GetMethod('Read').Invoke([Activator]::CreateInstance($adl), $o); Check 'no AMD driver: no crash' ([double]::IsNaN($o[1]))
# --- no power sensors, laptop, battery
$cfg = New-Object WattWidget.Settings
function Total($set, $with = $cfg) { $s = New-Object WattWidget.Sample; $s.CpuLoad = 50; $s.GpuLoad = 50; foreach ($k in $set.Keys) { $s.$k = $set[$k] }; [WattWidget.PowerModel]::Apply($s, $with); $s }
# only what is measured: nothing is added for parts without sensors
$a = Total @{ }; Check "no watt sensors: no watts, $($a.WattsOf)" ([double]::IsNaN($a.Watts) -and [double]::IsNaN($a.PsuLoad) -and $a.WattsOf -eq 'wNone')
$a = Total @{CpuWatts = 60; GpuWatts = 48 }; Check "both: $($a.Watts) W, $($a.WattsOf)" ($a.Watts -eq 108 -and $a.WattsOf -eq 'wBoth')
$a = Total @{GpuWatts = 48 }; Check "graphics only: $($a.Watts) W, $($a.WattsOf)" ($a.Watts -eq 48 -and $a.WattsOf -eq 'wGpu')
$a = Total @{CpuWatts = 60 }; Check "processor only: $($a.Watts) W, $($a.WattsOf)" ($a.Watts -eq 60 -and $a.WattsOf -eq 'wCpu')
$a = Total @{CpuWatts = 60; GpuWatts = 5; DiscreteGpu = $false }; Check "built-in graphics are not counted twice: $($a.Watts) W, $($a.WattsOf)" ($a.Watts -eq 60 -and $a.WattsOf -eq 'cpu')
$a = Total @{CpuWatts = 20; DiscreteGpu = $false; Laptop = $true }; Check "laptop on mains: $($a.Watts) W, no PSU load" ($a.Watts -eq 20 -and [double]::IsNaN($a.PsuLoad))
$a = Total @{BatteryWatts = 14.2; Laptop = $true }; Check 'laptop on battery: measured' ($a.Watts -eq 14.2 -and $a.WattsOf -eq 'battery')

# --- power supply
$D = [WattWidget.PsuDetector]; $none = New-Object byte[] 0
function Psu($source, $watts) { $c = New-Object WattWidget.Settings; $c.PsuSource = $source; if ($watts) { $c.PsuWatts = $watts }; $c }
$c = Psu 'Saved' 850; $D::Detect($c, "USB\VID_1B1C&PID_1C07\1234`0USB\VID_046D&PID_C52B\1", $none)
Check "a digital unit wins: $($c.PsuModel) $($c.PsuWatts)" ($c.PsuSource -eq 'Usb' -and $c.PsuWatts -eq 1000)
$c = Psu 'Usb' 1000; $D::Detect($c, '', $none); Check 'the digital unit is gone: unknown again' (-not $c.PsuKnown)
# the board's description: a processor record, the power supply records, the end
function Board($units) {
  $b = [Collections.Generic.List[byte]](New-Object byte[] 8)
  function Add-Record($type, $body, $texts) { $b.Add($type); $b.Add(4 + $body.Count); $b.AddRange([byte[]](0, 0)); if ($body) { $b.AddRange([byte[]]$body) }
    foreach ($t in $texts) { $b.AddRange([Text.Encoding]::ASCII.GetBytes($t)); $b.Add(0) }; if (-not $texts) { $b.Add(0) }; $b.Add(0) }
  Add-Record 4 (1, 2, 3) @('CPU0'); Add-Record 32 (0, 0) @()
  foreach ($u in $units) { Add-Record 39 (@(1, 1, 2, 3, 4, 5, 6, 7) + [BitConverter]::GetBytes([uint16]$u[1]) + @(0, 0)) @('Bay', $u[0], $u[0], $u[2], '1', $u[0], '1') }
  Add-Record 127 @() @(); , $b.ToArray() }
$dummy = 'To Be Filled By O.E.M.'
foreach ($p in @('Dell, 460 W', 460, @(, @('DELL', 460, 'CN01'))), @('nothing filled in', 0, @(, @($dummy, 0x8000, $dummy))), @('placeholder with a number', 0, @(, @('Default string', 500, 'Default string'))),
    @('a name without a rating', 0, @(, @('HP', 0x8000, '1'))), @('nonsense rating', 0, @(, @('HP', 5, '1'))), @('server with two units', 0, @(@('HP', 800, '1'), @('HP', 800, '2'))), @('no record', 0, @())) {
  $w = $D::FromBoard((Board $p[2])); Check "board, $($p[0]): $w W" ($w -eq $p[1]) }
$whole = Board @(, @('DELL', 460, 'CN01')); $cut = 0; foreach ($n in 0..($whole.Length - 1)) { $x = New-Object byte[] $n; [Array]::Copy($whole, $x, $n); [void]$D::FromBoard($x); $cut++ }; Check "damaged description: $cut cut-off copies, no error" ($cut -eq $whole.Length)
$c = Psu ''; $D::Detect($c, '', $whole); Check 'the board tells the rating' ($c.PsuSource -eq 'Board' -and $c.PsuWatts -eq 460)
$c = Psu 'Saved' 750; $D::Detect($c, '', $whole); Check 'the choice of the user stays' ($c.PsuSource -eq 'Saved' -and $c.PsuWatts -eq 750)
$c = Psu ''; $D::Choose($c, 1000); Check 'picked by hand: 1000 W' ($c.PsuKnown -and $c.PsuSource -eq 'Saved' -and $c.PsuWatts -eq 1000)
# unknown rating: watts, but no percent and no alarm; known rating: percent and alarm
foreach ($src in '', 'Saved') { $c = Psu $src; $a = New-Object WattWidget.Alerts
  foreach ($i in 1..10) { $s = Total @{CpuWatts = 250; GpuWatts = 420; CpuTemp = 60; GpuTemp = 60; CpuLoad = 100; GpuLoad = 100 } $c; $a.Apply($s, $c) }
  Check "rating '$src': $([int]$s.Watts) W, load $($s.PsuLoad), $($s.Psu), stress $([WattWidget.Stress]::Psu($s, $c))" ($(if ($src) { $s.Psu -eq 'Critical' -and $s.PsuLoad -gt 0.89 } else { $s.Psu -eq 'Normal' -and [double]::IsNaN($s.PsuLoad) -and $s.Watts -eq 670 -and [WattWidget.Stress]::Psu($s, $c) -lt 0.75 })) }

# --- this very computer, whatever it is: no error, and at least load and memory
$r = New-Object WattWidget.SensorReader; [void]$r.Read(); Start-Sleep -Milliseconds 1100; $x = $r.Read(); [WattWidget.PowerModel]::Apply($x, $cfg)
Check "this computer: $($r.Hardware.CpuName) | $($r.Hardware.GpuName) | load $([int]$x.CpuLoad)% | RAM $([int]$x.RamTotalGb) GB | $($x.Watts) W, $($x.WattsOf)" ($r.Hardware.CpuName -ne '' -and $x.CpuLoad -ge 0 -and $x.RamTotalGb -gt 0)

# --- installing and starting with Windows, in a folder and a registry key of its own
$s = New-Object WattWidget.Setup; $s.Folder = Join-Path ([IO.Path]::GetTempPath()) "WattWidgetTest $PID"; $s.StartMenu = Join-Path $s.Folder 'menu'; $s.Root = "Software\WattWidgetTest$PID"
$reg = "HKCU:\$($s.Root)"; $approved = "$reg\Explorer\StartupApproved\Run"
try {
  Check 'nothing there: not installed, no autostart' (-not $s.Installed -and -not $s.Autostart)
  $s.Autostart = $true
  Check 'switching autostart on also installs' ($s.Installed -and $s.Autostart -and (Get-ItemProperty "$reg\Run").WattWidget -eq "`"$($s.Exe)`"")
  Check 'the installed file is the same and not marked as downloaded' ((Get-FileHash $s.Exe).Hash -eq (Get-FileHash $Exe).Hash -and -not (Get-Item $s.Exe -Stream Zone.Identifier -ErrorAction SilentlyContinue))
  Check 'the same build is not an update' (-not $s.IsUpdate)
  $link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $s.StartMenu 'Watt Widget.lnk')); Check 'start menu shortcut' ($link.TargetPath -eq $s.Exe)
  $u = Get-ItemProperty "$reg\Uninstall\WattWidget"; Check "list of apps: $($u.DisplayName) $($u.DisplayVersion), $($u.EstimatedSize) KB" ($u.UninstallString -eq "`"$($s.Exe)`" --uninstall")
  [void](New-Item $approved -Force); Set-ItemProperty $approved WattWidget ([byte[]](3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8))
  Check 'switched off in Task Manager: shown as off' (-not $s.Autostart)
  $s.Autostart = $true; Check 'switched on here again: really on' ($s.Autostart -and $null -eq (Get-ItemProperty $approved).WattWidget)
  Set-ItemProperty $approved WattWidget ([byte[]](2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)); Check 'switched on in Task Manager: shown as on' $s.Autostart
  $s.Autostart = $false; Check 'switched off here' (-not $s.Autostart -and $s.Installed)
  [IO.File]::WriteAllText($s.Exe, 'an old broken file'); Check 'another file there: this one is an update' $s.IsUpdate
  $s.Autostart = $true; Set-Content (Join-Path $s.Folder 'settings.ini') 'Left=1'; $s.Uninstall()
  Check 'removed: registry, shortcut, settings' (-not (Test-Path "$reg\Uninstall\WattWidget") -and -not $s.Autostart -and -not (Test-Path (Join-Path $s.Folder 'settings.ini')) -and -not (Test-Path (Join-Path $s.StartMenu 'Watt Widget.lnk')))
  Remove-Item $s.StartMenu; $s.FinishRemoval(); $n = 0; while ((Test-Path $s.Folder) -and $n++ -lt 40) { Start-Sleep -Milliseconds 250 }
  Check 'the file and the folder are gone' (-not (Test-Path $s.Folder))
} finally { Remove-Item $reg -Recurse -Force -ErrorAction SilentlyContinue }

# --- new versions, from a small web server of our own that answers like GitHub
$port = 20000 + $PID % 20000; $site = "http://localhost:$port"; $here = (Resolve-Path $Exe).Path; $ver = $asm.GetName().Version
$ps = [PowerShell]::Create().AddScript({ param($site, $exe, $tag)
  $l = New-Object Net.HttpListener; $l.Prefixes.Add("$site/"); $l.Start()
  while ($true) { $c = $l.GetContext(); $r = $c.Response; $path = $c.Request.Url.AbsolutePath
    if ($path -eq '/stop') { $r.Close(); break }
    elseif ($path -eq '/releases/latest') { $r.StatusCode = 302; $r.Headers['Location'] = "$site/releases/tag/$tag" }
    elseif ($path -eq "/releases/download/$tag/WattWidget.exe") { $b = [IO.File]::ReadAllBytes($exe); $r.ContentLength64 = $b.Length; $r.OutputStream.Write($b, 0, $b.Length) }
    elseif ($path -eq '/none/releases/latest') { $r.StatusCode = 302; $r.Headers['Location'] = "$site/none/releases" }
    else { $r.StatusCode = 404 }
    $r.Close() }
  $l.Stop() }).AddArgument($site).AddArgument($here).AddArgument("v$($ver.ToString(3))")
[void]$ps.BeginInvoke(); Start-Sleep -Milliseconds 700
$up = New-Object WattWidget.Updater; $up.Site = $site; $up.File = Join-Path ([IO.Path]::GetTempPath()) "WattWidgetTest$PID.exe"; $script:p = 0
$new = $up.Latest(); Check "finds the latest release: $new" ($new -eq $ver)
$up.Download($new, [Action[double]] { param($x) $script:p = $x }); Check "downloads all of it: $([int]($script:p * 100))%" ((Get-FileHash $up.File).Hash -eq (Get-FileHash $here).Hash -and $script:p -eq 1)
$refused = $false; try { $up.Download([Version]'99.0.0.0', [Action[double]] { }) } catch { $refused = $true }; Check 'a file of another version is refused and deleted' ($refused -and -not (Test-Path $up.File))
$up.Site = "$site/none"; Check 'no releases yet: nothing' ($null -eq $up.Latest())
$up.Site = $site; try { [void](Invoke-WebRequest "$site/stop" -UseBasicParsing) } catch { }; Start-Sleep -Milliseconds 300
$quiet = $false; try { [void]$up.Latest() } catch { $quiet = $_.Exception.InnerException -is [Net.WebException] }; Check 'no internet: an error the program expects' $quiet
Check 'short names' ([WattWidget.Updater]::Short('1.6.0.0') -eq '1.6' -and [WattWidget.Updater]::Short('1.6.1.0') -eq '1.6.1')

# --- languages: every text in all three
foreach ($l in [WattWidget.L]::Codes) { [WattWidget.L]::Use($l); $empty = @([WattWidget.L]::Keys | Where-Object { -not [WattWidget.L]::T($_) }); Check "texts in $l" ($empty.Count -eq 0) }
Check "language of this Windows: $([WattWidget.L]::OfWindows())" ([WattWidget.L]::Codes -contains [WattWidget.L]::OfWindows())
Finish
