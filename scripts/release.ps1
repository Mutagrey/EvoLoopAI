param(
    [string]$RuntimeIdentifier = "win-x64",
    [string]$NuGetSource
)

$ErrorActionPreference = "Stop"

& (Join-Path $PSScriptRoot "build.ps1")
& (Join-Path $PSScriptRoot "test.ps1")
& (Join-Path $PSScriptRoot "publish.ps1") -RuntimeIdentifier $RuntimeIdentifier -NuGetSource $NuGetSource
& (Join-Path $PSScriptRoot "package.ps1") -RuntimeIdentifier $RuntimeIdentifier
