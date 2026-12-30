# Publishes the version in TabletHome.cs as a release on GitHub, where "Check for updates" finds it.
# Needs the GitHub command line program (gh), signed in. Raise the version and push to main first.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = [regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\TabletHome.cs"), 'AssemblyVersion\("([\d.]+)"\)').Groups[1].Value
if (-not $version) { throw 'No version found in TabletHome.cs.' }
if (git status --porcelain) { throw 'There are changes that are not committed.' }
git fetch origin main
if ((git rev-parse HEAD) -ne (git rev-parse origin/main)) { throw 'This is not what is on main at GitHub.' }
if (git ls-remote --tags origin "v$version") { throw "Version $version has been released already. Raise it in TabletHome.cs." }
& powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
if ($LASTEXITCODE) { throw 'The checks failed.' }
# In a folder of its own, because a running Tablet Home cannot be overwritten.
$out = Join-Path $env:TEMP ("TabletHomeRelease-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $out | Out-Null
try {
    Copy-Item TabletHome.cs, app.manifest, build.ps1 $out
    New-Item -ItemType Directory "$out\trackpad" | Out-Null
    Copy-Item trackpad\Trackpad.cs "$out\trackpad"
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$out\build.ps1"
    if ($LASTEXITCODE) { throw 'The build failed.' }
    gh release create "v$version" "$out\TabletHome.exe" --repo ahmadashwah/tablet-home --target (git rev-parse HEAD) --title "Tablet Home $version" --generate-notes
    if ($LASTEXITCODE) { throw 'GitHub did not accept the release.' }
}
finally { Remove-Item $out -Recurse -Force }
