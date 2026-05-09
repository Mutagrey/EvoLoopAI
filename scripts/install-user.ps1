param(
    [string]$SourceExe,
    [string]$InstallDirectory,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$defaultInstallDirectory = Join-Path $env:LOCALAPPDATA "LocalCodingAgent\bin"
if ([string]::IsNullOrWhiteSpace($InstallDirectory)) {
    $InstallDirectory = $defaultInstallDirectory
}

$installPath = Join-Path $InstallDirectory "agent.exe"

function Get-UserPathEntries {
    $userPath = [Environment]::GetEnvironmentVariable("Path", "User")
    if ([string]::IsNullOrWhiteSpace($userPath)) {
        return @()
    }

    return $userPath.Split([IO.Path]::PathSeparator) | Where-Object {
        -not [string]::IsNullOrWhiteSpace($_)
    }
}

function Set-UserPathEntries($entries) {
    $value = ($entries | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) -join [IO.Path]::PathSeparator
    [Environment]::SetEnvironmentVariable("Path", $value, "User")
}

function Normalize-PathEntry($path) {
    return $path.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
}

if ($Uninstall) {
    if (Test-Path $installPath) {
        Remove-Item $installPath -Force
    }

    $entries = Get-UserPathEntries | Where-Object {
        -not [string]::Equals((Normalize-PathEntry $_), (Normalize-PathEntry $InstallDirectory), [StringComparison]::OrdinalIgnoreCase)
    }
    Set-UserPathEntries $entries

    Write-Host "Removed agent from user install path: $InstallDirectory"
    Write-Host "Open a new terminal for PATH changes to take effect."
    exit 0
}

if ([string]::IsNullOrWhiteSpace($SourceExe)) {
    $repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
    $SourceExe = Join-Path $repoRoot "publish\win-x64\agent.exe"
}

if (-not (Test-Path $SourceExe)) {
    throw "Published executable not found: $SourceExe"
}

New-Item -ItemType Directory -Force -Path $InstallDirectory | Out-Null
Copy-Item -Force -Path $SourceExe -Destination $installPath

$entries = @(Get-UserPathEntries)
$alreadyOnPath = $entries | Where-Object {
    [string]::Equals((Normalize-PathEntry $_), (Normalize-PathEntry $InstallDirectory), [StringComparison]::OrdinalIgnoreCase)
}

if (-not $alreadyOnPath) {
    Set-UserPathEntries ($entries + $InstallDirectory)
}

Write-Host "Installed agent to: $installPath"
Write-Host "Open a new terminal, then run: agent version"
