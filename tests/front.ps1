# A click on the tray icon must bring an unpinned widget above the window in use. Real windows, no mouse.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe")
. "$PSScriptRoot\common.ps1" $Exe
$bf = [Reflection.BindingFlags]'NonPublic,Instance'
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Order { delegate bool P(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(P p, IntPtr l); [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, uint f);
public static bool OnTop(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; } public static void Bury(IntPtr h) { SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x13); }
public static int Place(IntPtr w) { int n = 0, at = -1; EnumWindows((h, l) => { if (h == w) at = n; n++; return true; }, IntPtr.Zero); return at; } }
'@
function Wait-Ui($ms) { $f = New-Object Windows.Threading.DispatcherFrame; $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromMilliseconds($ms)
  $t.Add_Tick({ $t.Stop(); $f.Continue = $false }.GetNewClosure()); $t.Start(); [Windows.Threading.Dispatcher]::PushFrame($f) }
# another program with a window in front, as on a computer in use
$other = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile -STA -Command "Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = ''Another program''; $f.StartPosition = ''Manual''; $f.SetBounds(40, 40, 380, 520); $f.Add_Shown({ $f.Activate() }); [void]$f.ShowDialog()"'
try {
  Wait-Ui 3000
  foreach ($blur in 0, 0.5) {
    $cfg = New-Object WattWidget.Settings; $cfg.Pinned = $false; $cfg.Opacity = 0.6; $cfg.Blur = $blur; $cfg.Left = 60; $cfg.Top = 60; $cfg.Notify = $cfg.Sound = $cfg.Banner = $false
    $c = New-Object WattWidget.Controller($cfg, $false); $win = $c.GetType().GetField('win', $bf).GetValue($c); $tray = $c.GetType().GetField('tray', $bf).GetValue($c); Wait-Ui 500
    $h = (New-Object Windows.Interop.WindowInteropHelper $win).Handle; $good = 0; $tries = 0
    while ($tries -lt 5) { [Order]::Bury($h); Wait-Ui 100; $front = [Order]::GetForegroundWindow(); $under = [Order]::Place($h) -gt [Order]::Place($front)
      [void]$tray.GetType().GetMethod('OnMouseClick', $bf).Invoke($tray, [object[]]@([Windows.Forms.MouseEventArgs]::new('Left', 1, 0, 0, 0))); Wait-Ui 100
      if ([Order]::GetForegroundWindow() -ne $front) { continue } # someone switched windows meanwhile
      $tries++; if ($under -and [Order]::Place($h) -lt [Order]::Place($front)) { $good++ } }
    Check "blur ${blur}: a click on the icon shows a covered widget, $good of $tries" ($good -eq $tries)
    Check "blur ${blur}: it does not stay above everything" (-not [Order]::OnTop($h))
    $c.GetType().GetField('timer', $bf).GetValue($c).Stop(); $tray.Visible = $false; $tray.Dispose(); $win.Close()
  }
} finally { if (-not $other.HasExited) { Stop-Process -Id $other.Id } }
Finish
