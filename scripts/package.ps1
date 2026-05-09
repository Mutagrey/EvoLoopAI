param(
    [string]$RuntimeIdentifier = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$publishDirectory = Join-Path $root "publish/$RuntimeIdentifier"
$distDirectory = Join-Path $root "dist"
$archive = Join-Path $distDirectory "agent-$RuntimeIdentifier.zip"
$binaryName = if ($RuntimeIdentifier.StartsWith("win-")) { "agent.exe" } else { "agent" }
$binary = Join-Path $publishDirectory $binaryName
$binaryCopy = Join-Path $distDirectory $(if ($RuntimeIdentifier.StartsWith("win-")) { "agent-$RuntimeIdentifier.exe" } else { "agent-$RuntimeIdentifier" })

if (-not (Test-Path $publishDirectory)) {
    throw "Publish directory not found: $publishDirectory"
}

if (-not (Test-Path $binary)) {
    throw "Published executable not found: $binary"
}

New-Item -ItemType Directory -Force -Path $distDirectory | Out-Null
Copy-Item -Force -Path $binary -Destination $binaryCopy
Compress-Archive -Path (Join-Path $publishDirectory "*") -DestinationPath $archive -Force
$checksum = Join-Path $distDirectory "agent-$RuntimeIdentifier.sha256"
Get-FileHash -Algorithm SHA256 $binaryCopy, $archive |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path $_.Path -Leaf)" } |
    Set-Content -Encoding ASCII $checksum
Write-Host $binaryCopy
Write-Host $archive
