# Makes LanoraSetup.exe and the finished website in build\site, with the downloads inside.
#   .\release.ps1            only on this computer
#   .\release.ps1 -Online    also puts the website online (the branch "gh-pages" on GitHub)
# Build the phone app and the laptop app first, see README.md.
param([switch]$Online)
$ErrorActionPreference = 'Stop'; $root = $PSScriptRoot; $site = Join-Path $root 'build\site'
$iscc = if ($env:ISCC) { $env:ISCC } else { 'D:\SofaTools\inno\ISCC.exe' }
$version = ([regex]'versionName = "([\d.]+)"').Match((Get-Content "$root\android\app\build.gradle.kts" -Raw)).Groups[1].Value
$laptop = (Get-Item "$root\Lanora\Lanora.exe").VersionInfo.ProductVersion
if ($laptop -ne $version) { throw "The laptop app is $laptop and the phone app is $version. Set both to the same version and build again." }
& $iscc /Qp "/DVersion=$version" "$root\installer\Lanora.iss"; if ($LASTEXITCODE) { throw 'The installer was not made.' }

if (Test-Path $site) { Remove-Item -Recurse -Force $site }
Copy-Item -Recurse "$root\site" $site; New-Item -ItemType Directory "$site\download" | Out-Null; New-Item -ItemType File "$site\.nojekyll" | Out-Null
Copy-Item "$root\build\release\LanoraSetup.exe", "$root\Lanora\Lanora.apk" "$site\download"
$facts = @{ VERSION = $version }
foreach ($f in @(@('WIN', 'LanoraSetup.exe'), @('APK', 'Lanora.apk'))) { $file = "$site\download\$($f[1])"; $facts["SIZE_$($f[0])"] = ((Get-Item $file).Length / 1MB).ToString('0.0', [Globalization.CultureInfo]::InvariantCulture); $facts["HASH_$($f[0])"] = (Get-FileHash $file).Hash }
$page = [IO.File]::ReadAllText("$site\index.html"); foreach ($k in $facts.Keys) { $page = $page.Replace("%$k%", $facts[$k]) }
if ($page -match '%[A-Z_]+%') { throw "Nothing was filled in for $($Matches[0])." }
[IO.File]::WriteAllText("$site\index.html", $page); $facts.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Name)  $($_.Value)" }

if ($Online) {
  $where = git -C $root remote get-url origin; $name = git -C $root config user.name; $mail = git -C $root config user.email
  Push-Location $site
  try {
    git init -q -b gh-pages; git add -A; git -c "user.name=$name" -c "user.email=$mail" commit -q -m "Website and downloads, version $version"; if ($LASTEXITCODE) { throw 'Nothing to put online.' }
    git push --force $where gh-pages; if ($LASTEXITCODE) { throw 'GitHub did not take it.' } # only the finished website lives in this branch, so old downloads do not pile up
  } finally { Pop-Location; Remove-Item -Recurse -Force "$site\.git" -ErrorAction SilentlyContinue }
}
