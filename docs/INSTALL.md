# Install

The MVP installs as a user-level Windows CLI. It does not require administrator rights.

The installed `agent.exe` is self-contained. It opens the TUI dashboard when run without arguments and dispatches command-line operations such as `agent chat`, `agent status`, and `agent server` when arguments are provided. It does not require dotnet on the target machine. Building or publishing from source still requires the .NET SDK.

## Publish

From the repository root:

```powershell
.\scripts\publish.ps1 -RuntimeIdentifier win-x64 -NuGetSource https://api.nuget.org/v3/index.json
.\scripts\package.ps1 -RuntimeIdentifier win-x64
```

This writes `agent.exe` to `publish/win-x64/` and `agent-win-x64.zip` to `dist/`.

If the machine does not already have the required .NET runtime packs, the publish step needs an approved internal or offline package source.

Scripted publish and packaging:

```powershell
.\scripts\publish.ps1 -RuntimeIdentifier win-x64 -NuGetSource https://api.nuget.org/v3/index.json
.\scripts\package.ps1 -RuntimeIdentifier win-x64
.\scripts\release.ps1 -RuntimeIdentifier win-x64 -NuGetSource https://api.nuget.org/v3/index.json
```

```cmd
set NUGET_SOURCE=https://api.nuget.org/v3/index.json
scripts\publish.cmd win-x64
scripts\package.cmd win-x64
scripts\release.cmd win-x64
```

```sh
NUGET_SOURCE=https://api.nuget.org/v3/index.json scripts/publish.sh win-x64
scripts/package.sh win-x64
NUGET_SOURCE=https://api.nuget.org/v3/index.json scripts/release.sh win-x64
```

The packaged files are written under `dist/`:

- `agent-win-x64.exe`
- `agent-win-x64.zip`
- `agent-win-x64.sha256`

Only `agent-win-x64.zip` is intended to be committed to the repository. It contains only the self-contained `agent.exe`; the direct `.exe`, checksum, and `publish/` output are local build artifacts.

## Install For Current User

```powershell
.\scripts\install-user.ps1
```

Or from `cmd.exe`:

```cmd
scripts\install-user.cmd
```

The script copies `publish/win-x64/agent.exe` to:

```text
%LOCALAPPDATA%\LocalCodingAgent\bin\agent.exe
```

It then adds that directory to the current user's `Path`. Open a new terminal after installation.

Validate:

```powershell
agent version
agent status
agent
```

`agent` opens the TUI. `agent --help` prints command-line usage.

## Custom Source Or Install Directory

```powershell
.\scripts\install-user.ps1 -SourceExe C:\path\agent.exe -InstallDirectory "$env:LOCALAPPDATA\LocalCodingAgent\bin"
```

## Uninstall

```powershell
.\scripts\install-user.ps1 -Uninstall
```

Or from `cmd.exe`:

```cmd
scripts\install-user.cmd /uninstall
```

The PowerShell uninstall also removes the install directory from the current user's `Path`. The `cmd.exe` uninstall removes the executable and prints the install directory so it can be removed from `Path` if no longer needed.
