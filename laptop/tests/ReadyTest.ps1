# Checks the "always ready" row and the page behind the code, with the finished app. Presses its buttons without touching the mouse.
# The test copy cannot be reached from outside, and its start entry is called "Lanora test" and is gone again at the end.
param([string]$Exe = "$PSScriptRoot\..\..\Lanora\Lanora.exe", [string]$Data = "$PSScriptRoot\..\..\build\ready-data")
$ErrorActionPreference = 'Stop'; $script:bad = 0; $Exe = (Resolve-Path $Exe).Path
function Test-That($ok, $what) { if ($ok) { "  ok   $what" } else { "  FAIL $what"; $script:bad++ } }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type 'using System; using System.Runtime.InteropServices; public static class Power { [DllImport("powrprof.dll")] static extern int CallNtPowerInformation(int what, IntPtr a, int b, out int state, int size); public static int State() { int s; CallNtPowerInformation(16, IntPtr.Zero, 0, out s, 4); return s & 3; } }'
$A = [Windows.Automation.AutomationElement]; $Scope = [Windows.Automation.TreeScope]
function Find-Name($in, $name, $ms = 5000) { $c = New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name); for ($t = 0; $t -lt $ms; $t += 100) { $e = $in.FindFirst($Scope::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 100 }; return $null }
function Push-Name($in, $name) { $c = New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($A::NameProperty, $name)), (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button))); $e = $null; for ($t = 0; $t -lt 50 -and !$e; $t++) { $e = $in.FindFirst($Scope::Descendants, $c); if (!$e) { Start-Sleep -Milliseconds 100 } }; if (!$e) { throw "no button '$name'" }; $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 500 }
function Get-Run { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').'Lanora test' }

# The door: what Windows knows about a program. Only reads.
$lib = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe)); $door = $lib.GetType('Lanora.Door'); $wall = New-Object -ComObject HNetCfg.FwPolicy2
if ($wall.FirewallEnabled($wall.CurrentProfileTypes)) {
  Test-That ("$($door::Look('C:\nobody\knows\this.exe'))" -eq 'Closed') 'a program nobody has allowed counts as kept out'
  $now = $wall.CurrentProfileTypes; $yes = @{}; $no = @{}; foreach ($r in $wall.Rules) { if ($r.Direction -eq 1 -and $r.Enabled -and $r.ApplicationName -and ($r.Profiles -band $now) -eq $now) { $app = [Environment]::ExpandEnvironmentVariables($r.ApplicationName); if ($r.Action -eq 0) { $no[$app] = 1 } else { $yes["$app|$($r.Protocol)"] = $app } } }
  $open = $yes.Values | Where-Object { !$no[$_] -and $yes["$_|6"] -and $yes["$_|17"] } | Select-Object -First 1; if ($open) { Test-That ("$($door::Look($open))" -eq 'Open') "a program that was allowed counts as open ($([IO.Path]::GetFileName($open)))" }
}
$rules = $door::Rules($Exe); Test-That ($rules.Count -eq 4) 'Windows accepts the shape of the four rules'
Test-That (!($rules | Where-Object { $_.RemoteAddresses -eq '*' -or $_.LocalPorts -eq '*' -or $_.ApplicationName -ne $Exe })) 'none of them is open to the internet, to every port or for another program'
Test-That (($rules | Where-Object { $_.Profiles -eq 4 -and $_.RemoteAddresses -ne 'LocalSubnet' }).Count -eq 0) 'on public Wi-Fi only the same network may knock'

if (Test-Path $Data) { Remove-Item -Recurse -Force $Data }
$env:LANORA_ONLY_HERE = '1'; $env:LANORA_DATA = $Data; $before = [Power]::State(); $app = Start-Process $Exe -PassThru
try {
  $c = New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($A::ProcessIdProperty, $app.Id)), (New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Lanora')))
  $w = $null; for ($t = 0; $t -lt 100 -and !$w; $t++) { Start-Sleep -Milliseconds 100; $w = $A::RootElement.FindFirst($Scope::Children, $c) }; Test-That ($null -ne $w) 'the app opens'
  Test-That ($null -ne (Find-Name $w 'Phones can connect')) 'the row says that phones can connect'
  Push-Name $w 'Stay awake'; Start-Sleep -Milliseconds 700
  $plugged = [int](Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty BatteryStatus) -ne 1; $want = if ($plugged) { 3 } else { $before }
  Test-That (([Power]::State() -band $want) -eq $want) "stay awake is on (plugged in: $plugged, before: $before, now: $([Power]::State()))"
  $card = if ($plugged) { 'Stay awake: While plugged in. Change' } else { 'Stay awake: Once it is plugged in. Change' }; Push-Name $w $card
  Push-Name $w 'All the time'; Test-That ([Power]::State() -eq 3) 'all the time: laptop and screen stay on'
  if ($before -eq 0) { Push-Name $w 'Let the screen go dark'; Test-That ([Power]::State() -eq 1) 'the screen may go dark, the laptop stays awake'; Push-Name $w 'Let the screen go dark' }
  Push-Name $w 'Off'; Test-That ([Power]::State() -eq $before) 'off: everything is as it was'; Push-Name $w 'Close'; Start-Sleep -Milliseconds 400
  Push-Name $w 'Start with Windows'; Start-Sleep -Milliseconds 400; Test-That ((Get-Run) -eq "`"$Exe`" --quiet") 'the start entry is written'
  Push-Name $w 'Start with Windows'; Start-Sleep -Milliseconds 400; Test-That ($null -eq (Get-Run)) 'and gone again'
  Push-Name $w 'Settings'; $n = Find-Name $w 'Name of this laptop'; $n.SetFocus(); $n.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Tom & "Anu" <b>x</b>'); Push-Name $w 'Close'; Start-Sleep -Milliseconds 400

  # The Add window blocks this call until it closes, so it is pressed from the side.
  $add = $w.FindFirst($Scope::Descendants, (New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($A::NameProperty, 'Add your phone or TV')), (New-Object Windows.Automation.PropertyCondition($A::ControlTypeProperty, [Windows.Automation.ControlType]::Button)))))
  $side = [PowerShell]::Create().AddScript({ param($e) $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }).AddArgument($add); $null = $side.BeginInvoke(); Start-Sleep -Milliseconds 1500
  $r = Invoke-WebRequest -UseBasicParsing 'http://127.0.0.1:47482/' -TimeoutSec 5; $link = [Net.WebUtility]::HtmlDecode(([regex]'id="go" href="([^"]+)"').Match($r.Content).Groups[1].Value)
  Test-That ($link -match '^intent://add\?h=127\.0\.0\.1&p=47480&i=[\w-]+#Intent;scheme=lanora;package=app\.lanora;S\.browser_fallback_url=http%3A%2F%2F127\.0\.0\.1%3A47482%2Flanora\.apk;end$') "the code's page opens the app: $link"
  Test-That ($r.Content.Contains('Tom &amp; &quot;Anu&quot; &lt;b&gt;x&lt;/b&gt;') -and !$r.Content.Contains('<b>x</b>') -and !$r.Content.Contains('{')-or $r.Content -notmatch '\{(NAME|OPEN|SIZE)\}' -and !$r.Content.Contains('<b>x</b>')) 'a name cannot smuggle anything into the page'
  Test-That ($r.Headers['Content-Security-Policy'] -match "default-src 'none'") 'the page may load nothing from elsewhere'
  $size = (Get-Item (Join-Path (Split-Path $Exe) 'Lanora.apk')).Length; foreach ($path in 'lanora.apk', 'tv', 'sofa.apk') { Test-That ((Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:47482/$path" -TimeoutSec 10).RawContentLength -eq $size) "/$path hands out the app" }
  foreach ($path in '../Lanora.exe', 'x', 'lanora.apkx') { $code = 200; try { $null = Invoke-WebRequest -UseBasicParsing "http://127.0.0.1:47482/$path" -TimeoutSec 5 } catch { $code = [int]$_.Exception.Response.StatusCode }; Test-That ($code -eq 404) "/$path hands out nothing" }
} catch { Test-That $false $_ } finally {
  Start-Process $Exe -ArgumentList '--quit' -Wait; if (!$app.WaitForExit(9000)) { Test-That $false 'it quits when asked'; Stop-Process -Id $app.Id } else { Test-That $true 'it quits when asked' }
  Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Lanora test' -ErrorAction SilentlyContinue; Remove-Item -Recurse -Force $Data -ErrorAction SilentlyContinue
}
if ($bad) { "$bad NOT GOOD"; exit 1 } else { 'ALL GOOD' }
