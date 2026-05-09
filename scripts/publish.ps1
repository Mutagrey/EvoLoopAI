param(
    [string]$RuntimeIdentifier = "win-x64",
    [string]$Configuration = "Release",
    [string]$NuGetSource
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$output = Join-Path $root "publish/$RuntimeIdentifier"
$project = Join-Path $root "src/Agent.Tui/Agent.Tui.csproj"
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error "dotnet SDK is required to publish from source. Published binaries do not require dotnet at runtime."
    exit 1
}

$args = @(
    "publish",
    $project,
    "-c", $Configuration,
    "-r", $RuntimeIdentifier,
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:PublishTrimmed=false",
    "-p:PublishReadyToRun=false",
    "-p:ValidateExecutableReferencesMatchSelfContained=false",
    "-p:NoWarn=NETSDK1179",
    "-o", $output
)

if (-not [string]::IsNullOrWhiteSpace($NuGetSource)) {
    $args += @("--source", $NuGetSource)
}

dotnet @args
