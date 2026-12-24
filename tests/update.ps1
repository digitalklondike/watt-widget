# Installs an old version, waits for the notice in the widget, clicks "Update" with the mouse and expects the
# latest GitHub release to take over. Only for a clean machine: it moves the mouse and installs for real.
param([switch]$Yes)
if (-not $env:CI -and -not $Yes) { throw 'This test moves the mouse and installs the program. Add -Yes if that is what you want.' }
$dir = "$env:LOCALAPPDATA\WattWidget"; if (Test-Path $dir) { throw 'Watt Widget is already here.' }
$old = Join-Path $env:TEMP 'old watt'; Copy-Item "$PSScriptRoot\.." $old -Recurse
$app = "$old\src\App.cs"; [IO.File]::WriteAllText($app, ([IO.File]::ReadAllText($app) -replace 'AssemblyVersion\("[\d.]+"\)', 'AssemblyVersion("0.9.0.0")'))
& "$old\build.ps1" | Out-Null
. "$PSScriptRoot\common.ps1" "$old\WattWidget.exe"
Add-Type -Namespace U -Name M -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();'
[void][U.M]::SetProcessDPIAware()
function Shot($name) { $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($p); try { $g.CopyFromScreen(0, 0, 0, 0, $b.Size); $p.Save("$PSScriptRoot\$name.png") } catch { "no screenshot: $_" } }
function Installed { try { [Diagnostics.FileVersionInfo]::GetVersionInfo("$dir\WattWidget.exe").FileVersion } catch { '' } }

[void](New-Item $dir -ItemType Directory); Set-Content "$dir\settings.ini" "Left=100`r`nTop=100`r`nLanguage=en`r`nPsuSource=Estimate`r`nColorOpacity=0.4"
$p = New-Object Diagnostics.Process; $p.StartInfo.FileName = "$old\WattWidget.exe"; $p.StartInfo.Arguments = '--install --no-autostart'; $p.StartInfo.UseShellExecute = $false; [void]$p.Start(); [void]$p.WaitForExit(30000)
Check "old version is installed: $(Installed)" ((Installed) -eq '0.9.0.0')
Start-Sleep 32; Shot 'update-1-notice'

# where the button is, from the same drawing code
$cfg = New-Object WattWidget.Settings; $cfg.Language = 'en'; $cfg.PsuSource = 'Estimate'; [WattWidget.L]::Use('en')
$latest = (New-Object WattWidget.Updater).Latest(); $v = New-Object WattWidget.WidgetView $cfg; $short = [WattWidget.Updater]::Short($latest)
$v.SetNotice([WattWidget.L]::T('newVersion', @($short)), $short, [WattWidget.L]::T('update')); $b = $v.NoticeButtonRect
[void][U.M]::SetCursorPos(100 + $b.X + $b.Width / 2, 100 + $b.Y + $b.Height / 2); Start-Sleep -Milliseconds 400
[U.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [U.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
$end = (Get-Date).AddSeconds(45); while ((Installed) -ne "$latest" -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300 }
Check "a click brings $latest, installed now: $(Installed)" ((Installed) -eq "$latest")
Start-Sleep 5; Shot 'update-2-after'
$run = @(Get-Process WattWidget -ErrorAction SilentlyContinue); Check 'the new version is running, once, from its folder' ($run.Count -eq 1 -and $run[0].Path -eq "$dir\WattWidget.exe")
$ini = Get-Content "$dir\settings.ini"; Check 'settings are kept, autostart is still off' ($ini -contains 'ColorOpacity=0.4' -and $ini -contains 'Language=en' -and -not (Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Run -ErrorAction SilentlyContinue).WattWidget)
Check 'the downloaded file is cleaned up' (-not (Test-Path "$env:TEMP\WattWidgetUpdate.exe"))
if (Test-Path "$dir\error.txt") { Get-Content "$dir\error.txt" }
Finish
