# Turns the processor temperature on and off for real, driver included. Only for a clean machine, as administrator.
# A virtual machine has no sensor to read: there the right answer is "no reading" and nothing left behind.
. "$PSScriptRoot\common.ps1"
if (-not $env:CI) { throw 'This test installs and removes a driver. It is only for a build server.' }
$exe = (Resolve-Path "$PSScriptRoot\..\WattWidget.exe").Path; $dir = 'C:\Program Files\Watt Widget Sensor'; $list = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
function Service($name) { [bool](Get-Service $name -ErrorAction SilentlyContinue) }
function Left { @(if (Test-Path $dir) { 'folder' }; if (Service WattWidgetSensor) { 'service' }; if (Test-Path "$list\WattWidgetSensor") { 'list of programs' }; if (Test-Path "$list\PawnIO") { 'driver' }; if (Test-Path 'C:\Program Files\PawnIO') { 'driver folder' }) -join ', ' }
# Runs the program and notes everything that was there meanwhile
function Run($file, $argument) {
  $p = New-Object Diagnostics.Process; $p.StartInfo.FileName = $file; $p.StartInfo.Arguments = $argument; $p.StartInfo.UseShellExecute = $false; [void]$p.Start(); $script:seen = @{}
  $end = (Get-Date).AddSeconds(90)
  while (-not $p.WaitForExit(200)) {
    if ((Get-Date) -gt $end) { $p.Kill(); Check "finishes in time: $argument" $false; break }
    if (Test-Path "$list\PawnIO") { $script:seen['driver installed'] = 1 }
    foreach ($s in 'PawnIO', 'WattWidgetSensor') { if ((Get-Service $s -ErrorAction SilentlyContinue).Status -eq 'Running') { $script:seen["$s running"] = 1 } }
  }
  $p.WaitForExit(); $p.ExitCode
}
"processor: $((Get-CimInstance Win32_Processor | Select-Object -First 1).Name)"
Check "clean before the test: $(Left)" ((Left) -eq '')

$hosts = "$env:WINDIR\System32\drivers\etc\hosts"; $was = [IO.File]::ReadAllText($hosts)
try { [IO.File]::WriteAllText($hosts, "$was`r`n127.0.0.1 github.com`r`n"); Clear-DnsClientCache; $code = Run $exe '--sensor-on' } finally { [IO.File]::WriteAllText($hosts, $was); Clear-DnsClientCache }
Check "no internet: result $code, left: $(Left)" ($code -eq 2 -and (Left) -eq '')

$code = Run $exe '--sensor-on'
Check "result $code (0 = temperature, 3 = no sensor here)" ($code -eq 0 -or $code -eq 3)
Check "on the way: $($seen.Keys -join ', ')" ($seen['driver installed'] -and $seen['PawnIO running'] -and $seen['WattWidgetSensor running'])
if ($code -eq 0) { $code = Run "$dir\WattWidgetSensor.exe" '--sensor-off'; Check "turned off: result $code" ($code -eq 0) }
$end = (Get-Date).AddSeconds(20); while ((Left) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
Check "nothing stays, the driver neither: $(Left)" ((Left) -eq '')

# as Windows does it from its list of programs: the file has to delete itself
[void](New-Item $dir -ItemType Directory); Copy-Item $exe "$dir\WattWidgetSensor.exe"; $code = Run "$dir\WattWidgetSensor.exe" '--sensor-off'
$end = (Get-Date).AddSeconds(20); while ((Left) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
Check "removes its own file: result $code, left: $(Left)" ($code -eq 0 -and (Left) -eq '')
$log = "$env:LOCALAPPDATA\WattWidget\error.txt"; if (Test-Path $log) { Get-Content $log }
Finish
