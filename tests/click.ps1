# Opens the list of programs with the real mouse. It takes the pointer for a few seconds, so on a computer in use it waits, then skips.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe", [switch]$Now)
. "$PSScriptRoot\common.ps1" $Exe
$bf = [Reflection.BindingFlags]'NonPublic,Instance'
function Wait-Ui($ms) { $f = New-Object Windows.Threading.DispatcherFrame; $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromMilliseconds($ms)
  $t.Add_Tick({ $t.Stop(); $f.Continue = $false }.GetNewClosure()); $t.Start(); [Windows.Threading.Dispatcher]::PushFrame($f) }
Add-Type -Namespace M -Name U -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
[StructLayout(LayoutKind.Sequential)] public struct LI { public uint Size, Time; }
[DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LI i);
[DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
[DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(P p);
public static double Idle() { var i = new LI(); i.Size = 8; GetLastInputInfo(ref i); return unchecked((uint)System.Environment.TickCount - i.Time) / 1000.0; }
'@
$cfg = New-Object WattWidget.Settings; $cfg.Language = 'ru'; $cfg.Sound = $false; $cfg.Notify = $false; $a = [Windows.SystemParameters]::WorkArea; $cfg.Left = $a.Left + 80; $cfg.Top = $a.Top + 80
$c = New-Object WattWidget.Controller($cfg, $false); $win = $c.GetType().GetField('win', $bf).GetValue($c); $v = $win.View
$h = (New-Object Windows.Interop.WindowInteropHelper $win).Handle
Wait-Ui 2000
$tries = 0; while (-not $Now -and [M.U]::Idle() -lt 20 -and $tries -lt 35) { Wait-Ui 1000; $tries++ }
if (-not $Now -and [M.U]::Idle() -lt 20) { "SKIPPED: someone is using the computer (idle $([int][M.U]::Idle()) s)" } else {
  $was = New-Object M.U+P; [void][M.U]::GetCursorPos([ref]$was)
  function At($x, $y) { $q = $v.PointToScreen((New-Object Windows.Point $x, $y)); $p = New-Object M.U+P; $p.X = $q.X; $p.Y = $q.Y; $p }
  function Mine($p) { [M.U]::WindowFromPoint($p) -eq $h }
  # the button goes up from another thread, because DragMove holds this one
  function Press($p, $dx) { if (-not (Mine $p)) { throw 'another window is there' }; [void][M.U]::SetCursorPos($p.X, $p.Y); Wait-Ui 120
    $ps = [PowerShell]::Create(); [void]$ps.AddScript({ param($x, $y, $dx) [M.U]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero); Start-Sleep -Milliseconds 90; if ($dx) { foreach ($i in 1..6) { [void][M.U]::SetCursorPos($x + $dx * $i / 6, $y); Start-Sleep -Milliseconds 25 } }; [M.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero) }).AddArgument($p.X).AddArgument($p.Y).AddArgument($dx)
    $r = $ps.BeginInvoke(); Wait-Ui 600; $ps.EndInvoke($r); $ps.Dispose() }
  try {
    $r = $v.PartRect('Cpu'); $x = $r.X + 40; $y = $r.Y + 60
    Press (At $x $y) 0; Check "a real click opens the list: $($v.Programs.Part)" ("$($v.Programs.Part)" -eq 'Cpu')
    Press (At $x $y) 0; Check 'a second click closes it' ("$($v.Programs.Part)" -eq 'None')
    $left = $win.Left; Press (At $x $y) 60; Check "dragging by the card moves the widget ($left -> $($win.Left)) and opens nothing" ($win.Left -gt $left + 20 -and "$($v.Programs.Part)" -eq 'None')
    Press (At $x $y) 0; Wait-Ui 2300; $before = $v.Programs.Describe(); $row = -1; foreach ($i in 0..2) { try { [void]$v.Programs.ButtonAt($v.ProgramsRect, $i, 0); $row = $i; break } catch { } }
    if ($row -ge 0) { $b = $v.Programs.ButtonAt($v.ProgramsRect, $row, 0); Press (At $b.X $b.Y) 0; Check "a real click on the cross only asks: $($v.Programs.Describe())" ($v.Programs.Describe() -match 'Ask')
      $b = $v.Programs.ButtonAt($v.ProgramsRect, $row, 1); Press (At $b.X $b.Y) 0; Check "'no' by mouse: $($v.Programs.Describe())" ($v.Programs.Describe() -notmatch 'Ask|Closing') } else { "no row with a button: $before" }
  } finally { [M.U]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero); [void][M.U]::SetCursorPos($was.X, $was.Y) }
}
$win.Close(); $c.GetType().GetField('tray', $bf).GetValue($c).Dispose()
Finish
