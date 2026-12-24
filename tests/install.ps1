# Installs, updates and removes the program for real. Only for a machine without Watt Widget, such as a build server.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe", [switch]$Yes)
. "$PSScriptRoot\common.ps1" $Exe
$dir = "$env:LOCALAPPDATA\WattWidget"; $inst = "$dir\WattWidget.exe"; $cv = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'
if (-not $env:CI -and -not $Yes) { throw 'This test really installs and removes the program. Add -Yes if that is what you want.' }
if (Test-Path $dir) { throw 'Watt Widget is already here. This test would delete it.' }
function Wait-For($what, [scriptblock]$ok, $seconds = 20) { $end = (Get-Date).AddSeconds($seconds); while (-not (& $ok) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }; Check $what ([bool](& $ok)) }
# Start-Process -Wait would also wait for the widget that the installer starts
function Run($file, $arguments) { $p = New-Object Diagnostics.Process; $p.StartInfo.FileName = $file; $p.StartInfo.Arguments = $arguments; $p.StartInfo.UseShellExecute = $false; [void]$p.Start(); if (-not $p.WaitForExit(30000)) { $p.Kill(); Check "finishes in time: $arguments" $false } }
function Copies { @(Get-Process WattWidget -ErrorAction SilentlyContinue) }
function Run-Value { (Get-ItemProperty "$cv\Run" -ErrorAction SilentlyContinue).WattWidget }
function Shot($name) {
  $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($p)
  try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $p.Save("$PSScriptRoot\$name.png") } catch { "no screenshot: $_" }
}

# as if downloaded with a browser
$got = "$env:TEMP\downloads test"; [void](New-Item $got -ItemType Directory -Force); Copy-Item $Exe "$got\WattWidget.exe"
$down = "$got\WattWidget.exe"; Set-Content $down -Stream Zone.Identifier "[ZoneTransfer]`r`nZoneId=3"

$si = New-Object Diagnostics.ProcessStartInfo $down; $si.UseShellExecute = $false; $p = [Diagnostics.Process]::Start($si); Start-Sleep 5; Shot 'welcome'
Check 'first start asks and changes nothing' (-not $p.HasExited -and -not (Test-Path $inst) -and -not (Run-Value))
$p.Kill(); $p.WaitForExit()

Run $down '--install'
Wait-For 'installed copy is running' { (Copies).Count -eq 1 -and (Copies)[0].Path -eq $inst }
Check 'starts with Windows' ((Run-Value) -eq "`"$inst`"")
Check 'in the start menu and in the list of apps' ((Test-Path "$([Environment]::GetFolderPath('Programs'))\Watt Widget.lnk") -and (Test-Path "$cv\Uninstall\WattWidget"))
Check 'not marked as downloaded' (-not (Get-Item $inst -Stream Zone.Identifier -ErrorAction SilentlyContinue))
Wait-For 'settings are saved' { Test-Path "$dir\settings.ini" }
Start-Sleep 5; Shot 'widget'
Check 'keeps running without errors' ((Copies).Count -eq 1 -and -not (Test-Path "$dir\error.txt"))
if (Test-Path "$dir\error.txt") { Get-Content "$dir\error.txt" }

$id = (Copies)[0].Id; Run $down ''; Start-Sleep 2
Check 'opening the same file again keeps the running copy' ((Copies).Count -eq 1 -and (Copies)[0].Id -eq $id)

# another build of the program: one byte more
$bytes = [IO.File]::ReadAllBytes($down); [IO.File]::WriteAllBytes($down, $bytes + [byte]0)
Run $down ''
Wait-For 'an update replaces the running copy' { (Copies).Count -eq 1 -and (Copies)[0].Id -ne $id -and (Get-Item $inst).Length -eq $bytes.Length + 1 }

# exactly what Windows does when Uninstall is clicked, without the final message
$u = (Get-ItemProperty "$cv\Uninstall\WattWidget").QuietUninstallString; Check "uninstall command: $u" ($u -match '^"(.+)" (.+)$')
Run $Matches[1] $Matches[2]
Wait-For 'removed: program, folder, autostart, start menu, list of apps' { -not (Copies) -and -not (Test-Path $dir) -and -not (Run-Value) -and -not (Test-Path "$cv\Uninstall\WattWidget") -and -not (Test-Path "$([Environment]::GetFolderPath('Programs'))\Watt Widget.lnk") } 40
Remove-Item $got -Recurse
Finish
