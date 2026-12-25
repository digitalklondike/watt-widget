# Who loads the processor, "go to" and "close": with small programs of our own, nothing else is touched.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe")
. "$PSScriptRoot\common.ps1" $Exe
$dir = Join-Path ([IO.Path]::GetTempPath()) "WattPrograms $PID"; [void](New-Item $dir -ItemType Directory)
$code = @'
using System; using System.Threading; using System.Windows.Forms; using System.Reflection;
[assembly: AssemblyTitle("NAME")]
static class P { [STAThread] static void Main() {
  string kind = "KIND"; int n = CORES;
  for (int i = 0; i < n; i++) new Thread(() => { while (true) { } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
  if (kind == "plain") { Thread.Sleep(90000); return; }
  var f = new Form { Text = "NAME", Width = 320, Height = 160, StartPosition = FormStartPosition.Manual, Left = 60, Top = 60 };
  if (kind == "asks") f.FormClosing += (s, e) => { e.Cancel = true; };
  if (kind == "hides") f.FormClosing += (s, e) => { e.Cancel = true; f.Hide(); };
  var t = new System.Windows.Forms.Timer { Interval = 90000 }; t.Tick += delegate { Environment.Exit(0); }; t.Start();
  Application.Run(f); } }
'@
$cores = [Environment]::ProcessorCount; $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"; $started = @{}
$kinds = @{ opens = 'Watt Test Opens'; asks = 'Watt Test Asks'; hides = 'Watt Test Hides'; plain = 'Watt Test Plain' }
$share = [Math]::Max(1, [int]($cores * 0.12))
foreach ($k in $kinds.Keys) { $src = "$dir\$k.cs"; [IO.File]::WriteAllText($src, $code.Replace('NAME', $kinds[$k]).Replace('KIND', $k).Replace('CORES', "$share"))
  & $csc /nologo /target:winexe "/out:$dir\WattTest_$k.exe" $src | Out-Null }
try {
  foreach ($k in $kinds.Keys) { $p = New-Object Diagnostics.Process; $p.StartInfo.FileName = "$dir\WattTest_$k.exe"; $p.StartInfo.UseShellExecute = $false; [void]$p.Start(); $started[$k] = $p }
  $list = New-Object WattWidget.ProgramList; Start-Sleep -Milliseconds 1200
  $list.Read($true, $false, $null); Check 'the first look brings no figures' ($null -eq $list.Cpu)
  foreach ($n in 1..4) { Start-Sleep -Milliseconds 500; $sw = [Diagnostics.Stopwatch]::StartNew(); $list.Read($true, $false, $null); $ms = $sw.Elapsed.TotalMilliseconds }
  function Of($k) { $list.Cpu | Where-Object { $_.Key -eq "WattTest_$k.exe" } }
  $expect = 100 * $share / $cores
  foreach ($k in $kinds.Keys) { $g = Of $k; $list.Describe($g); Check ("{0}: {1:N1}% (at most {2:N1}), windows {3}" -f $g.Name, $g.Load, $expect, $g.Windows.Count) ($g.Name -eq $kinds[$k] -and $g.Load -gt $expect * 0.3 -and $g.Load -lt $expect * 1.25 -and $g.Windows.Count -eq [int]($k -ne 'plain') -and $g.CanClose) }
  $me = $list.Cpu | Where-Object { $_.Processes.Pid -contains $PID }; $list.Describe($me); Check 'the widget itself cannot be closed from the list' (-not $me.CanClose)
  $sys = $list.Cpu | Where-Object { $_.Key -in 'Windows', 'Windows Defender', 'csrss.exe', 'svchost.exe', 'System', 'explorer.exe', 'dwm.exe' }; $sys | ForEach-Object { $list.Describe($_) }
  Check "parts of Windows cannot be closed: $($sys.Key -join ', ')" (@($sys | Where-Object CanClose).Count -eq 0 -and $sys.Key -contains 'Windows')
  Check 'parts of Windows share one row' (@($list.Cpu | Where-Object Key -eq 'Windows').Count -eq 1 -and -not (Compare-Object @($sys.Key | Where-Object { $_ -notin 'Windows', 'Windows Defender', 'explorer.exe' }) @()))
  Check 'a stranger called svchost is not taken for Windows' ([WattWidget.ProgramList]::KeyOf('svchost.exe', 'C:\Temp\svchost.exe') -eq 'svchost.exe' -and [WattWidget.ProgramList]::KeyOf('svchost.exe', "$env:WINDIR\System32\svchost.exe") -eq 'Windows')
  "a look takes $([int]$ms) ms with $(@(Get-Process).Count) processes"

  # --- the list in the widget, only with our programs
  $script:clock = [DateTime]::UtcNow
  function Panel { $p = New-Object WattWidget.ProgramPanel; $p.Now = [Func[DateTime]] { $script:clock }; $p.Open('Cpu'); $p }
  function Feed($p, $inside, [string[]]$only) { $l = New-Object 'Collections.Generic.List[WattWidget.LoadedProgram]'; $list.Cpu | Where-Object { $_.Key -in ($only | ForEach-Object { "WattTest_$_.exe" }) } | ForEach-Object { $list.Describe($_); $_.Load = [Math]::Max(5, $_.Load); $l.Add($_) }; $p.Update($l, $inside) }
  function Look { Start-Sleep -Milliseconds 400; $list.Read($true, $false, $null) }
  $box = New-Object Windows.Rect 8, 0, 296, 136
  function Press($p, $button) { $script:clock = $script:clock.AddSeconds(1); [void]$p.Click($box, $p.ButtonAt($box, 0, $button)) }

  $p = Panel; Check 'before the figures: looking' ($p.Describe() -eq '?')
  Feed $p $false @('opens'); Press $p 1; Start-Sleep -Milliseconds 300
  Add-Type -Namespace U -Name W -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);'
  $w = $started.opens.MainWindowHandle; Check "'go to' brings the window to the front or at least out of the taskbar" ([U.W]::GetForegroundWindow() -eq $w -or -not [U.W]::IsIconic($w))
  Press $p 0; Check 'the cross only asks' ($p.Describe() -eq 'Watt Test Opens:AskClose' -and -not $started.opens.HasExited)
  [void]$p.Click($box, $p.ButtonAt($box, 0, 0)); Start-Sleep -Milliseconds 300; Check 'a double click on the cross is not a yes' ($p.Describe() -eq 'Watt Test Opens:AskClose' -and -not $started.opens.HasExited)
  Press $p 1; Check "'no' changes nothing" ($p.Describe() -eq 'Watt Test Opens:Program' -and -not $started.opens.HasExited)
  Press $p 0; Look; Feed $p $false @('opens'); $script:clock = $script:clock.AddSeconds(13); Feed $p $false @('opens'); Check 'a forgotten question goes away' ($p.Describe() -eq 'Watt Test Opens:Program')
  Press $p 0; Press $p 0; [void]$started.opens.WaitForExit(4000); Look; Feed $p $true @('opens'); Check "yes closes it: $($p.Describe())" ($started.opens.HasExited -and $p.Describe() -eq 'Watt Test Opens:Closed')
  $script:clock = $script:clock.AddSeconds(5); Look; Feed $p $false @('asks'); Feed $p $false @('asks'); Check "then the next one takes the place: $($p.Describe())" ($p.Describe() -eq 'Watt Test Asks:Program')

  Press $p 0; Press $p 0; Look; Feed $p $true @('asks'); Check 'it did not close at once: waiting' ($p.Describe() -eq 'Watt Test Asks:Closing')
  $script:clock = $script:clock.AddSeconds(5); Look; Feed $p $true @('asks'); Check 'it asks to save: the widget says so and ends nothing' ($p.Describe() -eq 'Watt Test Asks:Stuck' -and -not $started.asks.HasExited)
  Press $p 0; Check 'ending is a question of its own' ($p.Describe() -eq 'Watt Test Asks:AskEnd' -and -not $started.asks.HasExited)
  Press $p 0; [void]$started.asks.WaitForExit(3000); Check 'ended after the second yes' $started.asks.HasExited

  $p = Panel; Look; Feed $p $false @('hides'); Press $p 0; Press $p 0; Start-Sleep -Milliseconds 500; $script:clock = $script:clock.AddSeconds(5); Look; Feed $p $true @('hides')
  Check "closed to the background: $($p.Describe())" ($p.Describe() -eq 'Watt Test Hides:Background'); Press $p 1; Check "'leave' leaves it" (-not $started.hides.HasExited -and $p.Describe() -eq 'Watt Test Hides:Program')
  $p = Panel; Look; Feed $p $false @('plain'); Press $p 0; Check 'no window: the question is about ending' ($p.Describe() -eq 'Watt Test Plain:AskEnd' -and -not $started.plain.HasExited)
  Press $p 0; [void]$started.plain.WaitForExit(3000); Look; Feed $p $true @('plain'); Check "ended: $($p.Describe())" ($started.plain.HasExited -and $p.Describe() -eq 'Watt Test Plain:Closed')

  # --- rows do not move under the pointer
  function Fake($name, $load) { $g = New-Object WattWidget.LoadedProgram; $g.Key = $name; $g.Name = $name; $g.Load = $load; $g.CanClose = $true; $g }
  function Fakes([object[]]$x) { $l = New-Object 'Collections.Generic.List[WattWidget.LoadedProgram]'; foreach ($g in $x) { $l.Add($g) }; , $l }
  $p = Panel; $p.Update((Fakes @((Fake A 40), (Fake B 20), (Fake C 5), (Fake D 1))), $false); $p.Update((Fakes @((Fake D 90), (Fake B 50), (Fake A 3), (Fake C 2))), $true)
  Check 'pointer over the list: the order stays' ($p.Describe() -eq 'A:Program B:Program C:Program')
  $p.Update((Fakes @((Fake D 90), (Fake B 50), (Fake A 3), (Fake C 2))), $false); Check 'pointer away: the busiest first, three of them' ($p.Describe() -eq 'D:Program B:Program A:Program')
  $p.Update((Fakes @((Fake A 0.1))), $false); Check 'nothing loads: empty' ($p.Describe() -eq '')

  # --- who gets the blame
  Check 'one clear cause is named, a small one is not' ([WattWidget.Alerts]::Blame((Fakes @((Fake A 40)))).Name -eq 'A' -and $null -eq [WattWidget.Alerts]::Blame((Fakes @((Fake A 9)))) -and $null -eq [WattWidget.Alerts]::Blame($null))
  Check 'names from files' ([WattWidget.LoadedProgram].Assembly.GetType('WattWidget.ProgramList')::Clean("Some$([char]0xAE) App.exe", '', 'x') -eq 'Some App' -and [WattWidget.ProgramList]::Clean('', 'Prod', 'x') -eq 'Prod' -and [WattWidget.ProgramList]::Clean(('long ' * 20), '', 'x') -eq 'x')
} finally { foreach ($p in $started.Values) { if (-not $p.HasExited) { $p.Kill(); [void]$p.WaitForExit(3000) } }; Start-Sleep -Milliseconds 300; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
Finish
