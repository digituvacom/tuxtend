# Tuxtend: builds single-file apps for Windows and Linux into dist\
# Requires the .NET 10 SDK (winget install Microsoft.DotNet.SDK.10)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $PSScriptRoot "Tuxtend\Tuxtend.csproj"
$dist = Join-Path $root "dist"

foreach ($rid in "win-x64", "linux-x64", "linux-arm64") {
    dotnet publish $proj -c Release -r $rid -o (Join-Path $dist $rid) -nologo
    if ($LASTEXITCODE -ne 0) { throw "publish $rid failed" }
}

# Renamed copies for GitHub Releases
$rel = Join-Path $dist "release"
New-Item -ItemType Directory -Force $rel | Out-Null
Copy-Item (Join-Path $dist "win-x64\Tuxtend.exe") (Join-Path $rel "Tuxtend.exe") -Force
Copy-Item (Join-Path $dist "linux-x64\Tuxtend") (Join-Path $rel "Tuxtend-linux-x64") -Force
Copy-Item (Join-Path $dist "linux-arm64\Tuxtend") (Join-Path $rel "Tuxtend-linux-arm64") -Force
Get-ChildItem $rel -File | Select-Object Name, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }
