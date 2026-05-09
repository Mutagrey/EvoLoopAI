param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$DotNetArgs
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error "dotnet SDK is required to build from source. Install .NET SDK 6.0+ or use a published self-contained binary."
    exit 1
}

dotnet build (Join-Path $root "Agent.sln") @DotNetArgs
