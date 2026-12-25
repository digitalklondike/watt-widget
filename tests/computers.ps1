# What people with other computers see: no helper programs, no graphics card, damaged counters, laptops. Run on any machine.
param([string]$Exe = "$PSScriptRoot\..\WattWidget.exe")
. "$PSScriptRoot\common.ps1" $Exe
$bf = [Reflection.BindingFlags]'NonPublic,Instance'; $sf = [Reflection.BindingFlags]'Public,NonPublic,Static'; $nan = [double]::NaN
function N($x) { [double]::IsNaN($x) }
function Zones([object[]]$x) { $l = New-Object 'Collections.Generic.List[Collections.Generic.KeyValuePair[string,double]]'; foreach ($z in $x) { $l.Add((New-Object 'Collections.Generic.KeyValuePair[string,double]' $z[0], $z[1])) }; , $l }

# --- temperature zones of the computer
$z = New-Object WattWidget.ThermalZones; foreach ($i in 1..100) { $t = $z.Choose((Zones @(, @('\_TZ.TZ00', 27.8))), 50) }; Check 'a desktop dummy that always says 28 is not shown' (N $t)
$z = New-Object WattWidget.ThermalZones; foreach ($i in 0..20) { $t = $z.Choose((Zones @(@('\_TZ.THM0', (50 + $i)), @('\_TZ.BATZ', (30 + $i / 4)))), 60) }; Check "a laptop: the hottest live zone, $t" ($t -eq 70)
$z = New-Object WattWidget.ThermalZones; foreach ($i in 0..20) { $t = $z.Choose((Zones @(@('\_TZ.CPUZ', (50 + $i)), @('\_TZ.GFXZ', (60 + $i)))), 60) }; Check "a zone named after the processor goes first, $t" ($t -eq 70)
$z = New-Object WattWidget.ThermalZones; foreach ($i in 0..40) { $t = $z.Choose((Zones @(, @('\_TZ.TZ01', (30 + $i / 5)))), 95) }; Check 'cool while the processor works hard: not the processor' (N $t)
$z = New-Object WattWidget.ThermalZones; foreach ($i in 0..20) { $t = $z.Choose((Zones @(, @('\_TZ.TZ01', (-273 + $i * 30)))), 10) }; Check 'nonsense figures are ignored' ((N $t) -or $t -le 115)

# --- the load without performance counters, next to the usual one
$sensors = New-Object WattWidget.SensorReader; $times = New-Object WattWidget.CpuTimes; Check 'the first look brings no load' (N $times.Read())
$ab = $asm.GetType('WattWidget.Afterburner').GetField('MapName', $sf); $ab.SetValue($null, 'nothing')
$a = @(); $b = @(); foreach ($i in 1..6) { Start-Sleep -Milliseconds 700; $s = $sensors.Read(); $a += $s.CpuLoad; $b += $times.Read() }
$ma = ($a | Measure-Object -Average).Average; $mb = ($b | Measure-Object -Average).Average; Check ("load by counters {0:N0}%, by the clock {1:N0}%" -f $ma, $mb) ($ma -ge 0 -and $ma -le 100 -and $mb -ge 0 -and $mb -le 100)
$h = $sensors.Hardware; "this computer: $($h.CpuName) x$([WattWidget.Processors]::Count), graphics '$($h.GpuName)', laptop $($h.Laptop)"
"without helper programs: CPU $([Math]::Round($s.CpuLoad))% $([Math]::Round($s.CpuTemp, 1)) deg $([Math]::Round($s.CpuWatts, 1)) W, GPU $([Math]::Round($s.GpuLoad))% $([Math]::Round($s.GpuTemp, 1)) deg $([Math]::Round($s.GpuWatts, 1)) W"
Check 'load and memory are always known' (-not (N $s.CpuLoad) -and $s.RamTotalGb -gt 0.5)
$cfg = New-Object WattWidget.Settings; [WattWidget.PowerModel]::Apply($s, $cfg); Check "watts from the wall: $([Math]::Round($s.WallWatts))" ($s.WallWatts -gt 5 -or ($s.DiscreteGpu -and (N $s.GpuLoad)))
Check 'all processors are counted' ([WattWidget.Processors]::Count -ge [Environment]::ProcessorCount)
$none = [Activator]::CreateInstance($asm.GetType('WattWidget.CounterList'), [object[]]@('\No Such Thing(*)\Power')); Check 'a counter this Windows does not have: no error' ($null -eq $none.GetType().GetMethod('Read').Invoke($none, @()))
$sensors.Dispose()

# --- the widget's own reading of the sensor: figures as the processors give them
$lim = 0.0; $cs = [WattWidget.CpuSensor]
Check 'Intel: 100 minus 37 left' ($cs::Intel([uint64](100 -shl 16), [uint64](37 -shl 16), [ref]$lim) -eq 63 -and $lim -eq 100)
Check 'a virtual machine answers with zeros: nothing is shown' ((N $cs::Intel([uint64]0, [uint64]0, [ref]$lim)) -and (N $cs::Amd([uint32]0, 0)))
Check 'Ryzen: plain, with the other scale, and an early one with its offset' ($cs::Amd([uint32](520 -shl 21), 0) -eq 65 -and $cs::Amd([uint32]((912 -shl 21) -bor 0x80000), 0) -eq 65 -and $cs::Amd([uint32](680 -shl 21), $cs::AmdOffset('AMD Ryzen 7 1800X Eight-Core Processor')) -eq 65)
Check 'offsets only where they belong' ($cs::AmdOffset('AMD Ryzen 7 2700X Eight-Core Processor') -eq 10 -and $cs::AmdOffset('AMD Ryzen Threadripper 1950X 16-Core Processor') -eq 27 -and $cs::AmdOffset('AMD Ryzen 7 7800X3D 8-Core Processor') -eq 0 -and $cs::AmdOffset('AMD Ryzen 5 1600 Six-Core Processor') -eq 0)
Check 'which processors can be read' ($cs::Supported('Intel64 Family 6 Model 183 Stepping 1') -and $cs::Supported('AMD64 Family 25 Model 97 Stepping 2') -and -not $cs::Supported('AMD64 Family 21 Model 2 Stepping 0') -and -not $cs::Supported('ARMv8 (64-bit) Family 8 Model 1 Revision 201') -and -not $cs::Supported(''))
$st = [WattWidget.SharedTemperature]; $name = "WattTest$PID"; $map = $st::Create($name); $st::Write($map, 61.5, 100); Check 'the service hands the figure over' ($st::Read($name, [ref]$lim) -eq 61.5 -and $lim -eq 100)
$old = $map.CreateViewAccessor(); $old.Write(8, [DateTime]::UtcNow.AddSeconds(-10).Ticks); Check 'a stopped service: an old figure is not shown' (N $st::Read($name, [ref]$lim)); $old.Dispose(); $map.Dispose(); Check 'no service: no error' (N $st::Read($name, [ref]$lim))

# --- the button in the processor card
$cfg = New-Object WattWidget.Settings; $cfg.Language = 'en'; [WattWidget.L]::Use('en'); $v = New-Object WattWidget.WidgetView $cfg; $script:asked = 0; $v.add_TurnOnClicked([Action] { $script:asked++ })
$s = New-Object WattWidget.Sample; $s.CpuLoad = 20; $v.Update($s); Check 'no button where the sensor cannot be read' $v.TurnOnRect.IsEmpty
$v.CanTurnOn = $true; $r = $v.TurnOnRect; [void]$v.HandleClick((New-Object Windows.Point ($r.X + 5), ($r.Y + 5))); Check 'the button asks to turn it on' ($script:asked -eq 1); $s.CpuTemp = 50; $v.Update($s); Check 'with a temperature there is no button' $v.TurnOnRect.IsEmpty
foreach ($case in @(0, $null), @(1223, 'permission'), @(2, 'download'), @(3, 'did not give'), @(1, 'Could not')) { $w = New-Object WattWidget.SensorWindow 'Dark'; $code = $case[0]; $w.Ask = [Func[bool, int]]([Linq.Expressions.Expression]::Lambda([Func[bool, int]], [Linq.Expressions.Expression]::Constant([int]$code), [Linq.Expressions.ParameterExpression[]]@([Linq.Expressions.Expression]::Parameter([bool])))).Compile()
  $script:closed = $false; $w.add_Closed({ $script:closed = $true }); $w.Opacity = 0; $w.ShowActivated = $false; $w.Show(); $w.Dispatcher.Invoke([Action] { $w.TurnOn() }); $f = New-Object Windows.Threading.DispatcherFrame; $t = New-Object Windows.Threading.DispatcherTimer; $t.Interval = [TimeSpan]::FromMilliseconds(400); $t.Add_Tick({ $t.Stop(); $f.Continue = $false }); $t.Start(); [Windows.Threading.Dispatcher]::PushFrame($f)
  if ($null -eq $case[1]) { Check 'turned on: the window closes' $script:closed } else { $text = $w.Content.FindName('Main').Text; Check "result $($code): $text" (-not $script:closed -and $text -match $case[1]); $w.Close() } }

# --- hard work without a temperature
$al = New-Object WattWidget.Alerts; foreach ($i in 1..59) { $r = $al.Busy(99) }; Check 'busy for less than a minute: quiet' (-not $r); Check 'a minute: busy' $al.Busy(99)
foreach ($i in 1..5) { $r = $al.Busy(30) }; Check 'a short pause changes nothing' $r; foreach ($i in 1..6) { $r = $al.Busy(30) }; Check 'a longer one does' (-not $r)
$al = New-Object WattWidget.Alerts; foreach ($i in 1..100) { $r = $al.Busy($(if ($i % 2) { 95 } else { 40 })) }; Check 'an uneven load is not "hard work"' (-not $r); foreach ($i in 1..100) { $r = $al.Busy($nan) }; Check 'unknown load: quiet' (-not $r)

# --- the line in the widget
$cfg = New-Object WattWidget.Settings; $cfg.Language = 'en'; $cfg.Sound = $cfg.Notify = $false; $c = New-Object WattWidget.Controller($cfg, $false); $t = $c.GetType(); $t.GetField('timer', $bf).GetValue($c).Stop()
$win = $t.GetField('win', $bf).GetValue($c); $v = $win.View; function Line { $v.GetType().GetField('noticeText', $bf).GetValue($v) }
function Say($busy, $level) { $s = New-Object WattWidget.Sample; $s.CpuLoad = 97; $s.CpuBusy = $busy; $s.Cpu = $level; $g = New-Object WattWidget.LoadedProgram; $g.Name = 'Blender'; $g.Load = 80; $s.CpuBy = $g; $o = [object[]]::new(1); $o[0] = $s.PSObject.BaseObject; [void]$t.GetMethod('UpdateHeat', $bf).Invoke($c, $o) }
Say $true 'Normal'; Check "no temperature, long hard work: '$(Line)'" ((Line) -match 'Blender' -and (Line) -notmatch 'heat'); Say $false 'Normal'; Check 'and it goes away' ($null -eq (Line)); Say $false 'Warning'; Check "with a temperature: '$(Line)'" ((Line) -match 'heats')
$v.Toggle('Gpu'); foreach ($i in 1..7) { $v.Programs.Update($null, $false) }; Check 'no figures for the graphics card: the list stays without rows, no error' ($v.Programs.Describe() -eq '?')
$win.Close(); $t.GetField('tray', $bf).GetValue($c).Dispose()

# --- every kind of missing sensor is drawn without an error, in every language, theme and shape
$n = 0; foreach ($lang in 'ru', 'en', 'uk') { foreach ($compact in $false, $true) { foreach ($k in 0..15) { $cfg = New-Object WattWidget.Settings; $cfg.Language = $lang; $cfg.Compact = $compact; [WattWidget.L]::Use($lang); $v = New-Object WattWidget.WidgetView $cfg
  $s = New-Object WattWidget.Sample; if ($k -band 1) { $s.CpuTemp = 60; $s.CpuTempRough = $true }; if ($k -band 2) { $s.GpuLoad = 40; $s.GpuTemp = 55 }; if ($k -band 4) { $s.CpuLoad = 30; $s.CpuWatts = 40 }; if ($k -band 8) { $s.Laptop = $true; $s.DiscreteGpu = $false }
  [WattWidget.PowerModel]::Apply($s, $cfg); $v.Update($s); $v.Toggle('Cpu'); $v.Measure((New-Object Windows.Size 700, 900)); $v.Arrange((New-Object Windows.Rect 0, 0, $v.Width, $v.Height)); $v.UpdateLayout(); $n++ } } }
Check "$n combinations of missing sensors drawn" ($n -eq 96)
Finish
