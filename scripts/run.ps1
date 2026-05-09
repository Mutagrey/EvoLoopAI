param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$AgentArgs
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$published = Join-Path $root "publish/win-x64/agent.exe"

if (Test-Path $published) {
    & $published @AgentArgs
    exit $LASTEXITCODE
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if ($dotnet) {
    dotnet run --project (Join-Path $root "src/Agent.Cli") -- @AgentArgs
    exit $LASTEXITCODE
}

Write-Error "No published agent.exe found and dotnet is not installed. Expected binary: $published"
exit 1
