# Builds the laptop app with the tools already on this computer. Nothing is downloaded.
param([string]$What = 'app')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $build = Join-Path $root 'build'
$env:TMP = $env:TEMP = Join-Path $build 'tmp'
New-Item -ItemType Directory -Force $env:TMP | Out-Null
$vs = if ($env:VSROOT) { $env:VSROOT } else { 'D:\VS2022\Product' }
$csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'System','System.Core','System.Web.Extensions','System.Security','System.Drawing','System.Windows.Forms','System.Xaml','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationTypes','WPF\UIAutomationProvider','Microsoft.CSharp' | ForEach-Object { "/r:$fx\$_.dll" }
$common = @('/nologo','/langversion:latest','/optimize+','/platform:x64','/nowarn:1591,0067','/utf8output',"/win32manifest:$root\laptop\app.manifest") + $refs
$core = Get-ChildItem "$root\laptop\*.cs" | Where-Object { $_.Name -notmatch '^Ui|^Program|^Ready' } | ForEach-Object FullName
$tests = @{ 'record-test' = 'RecordTest'; 'link-test' = 'LinkTest'; 'stage' = 'StageTest' }
if ($tests[$What]) {
  $name = $tests[$What]
  & $csc @common /target:exe "/out:$build\$name.exe" @core "$root\laptop\tests\$name.cs"
} else {
  $out = Join-Path $root 'Lanora'
  New-Item -ItemType Directory -Force "$out\look" | Out-Null
  # A running Lanora.exe cannot be overwritten, but it can be moved aside. The new one is used from the next start.
  Get-ChildItem $build -Filter "Lanora-old-*" | Remove-Item -Force -ErrorAction SilentlyContinue
  if (Test-Path "$out\Lanora.exe") { Move-Item "$out\Lanora.exe" "$build\Lanora-old-$PID.exe" -Force }
  & $csc @common /target:winexe "/win32icon:$root\laptop\assets\lanora.ico" "/resource:$root\laptop\phone.html,phone.html" "/out:$out\Lanora.exe" (Get-ChildItem "$root\laptop\*.cs" | ForEach-Object FullName)
  if ($LASTEXITCODE -eq 0) {
    # Only what changed. A file that a running Lanora keeps open is moved aside first, like Lanora.exe.
    $copy = { param($from, $to)
      $t = Join-Path $to (Split-Path $from -Leaf)
      if ((Test-Path $t) -and (Get-FileHash $from).Hash -eq (Get-FileHash $t).Hash) { return }
      try { Copy-Item $from $to -Force } catch { Move-Item $t (Join-Path $build "Lanora-old-$PID-$(Split-Path $t -Leaf)") -Force; Copy-Item $from $to -Force }
    }
    & $copy "$build\LanoraEngine.dll" $out
    foreach ($f in (Get-ChildItem "$root\laptop\assets\*.ttf").FullName + "$root\laptop\assets\FONT-LICENSE.txt" + "$root\laptop\assets\lanora.ico") { & $copy $f "$out\look" }
    $apk = Join-Path $build 'Lanora.apk'; if (Test-Path $apk) { Copy-Item $apk $out -Force }
  }
}
exit $LASTEXITCODE
