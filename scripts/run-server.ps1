param(
    [string]$Workspace,
    [string]$Listen = "http://127.0.0.1:5057"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
if ([string]::IsNullOrWhiteSpace($Workspace)) {
    $Workspace = $root
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error "Agent.Server is a development host and requires dotnet. The dependency-free artifact is the CLI agent binary."
    exit 1
}

dotnet run --project (Join-Path $root "src/Agent.Server") -- --workspace $Workspace --listen $Listen
