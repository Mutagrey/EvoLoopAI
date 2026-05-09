# Local Coding Agent

.NET CLI-first, local-first coding agent inspired by Pi's architecture.

The current implementation covers the CLI MVP through branchable sessions and approval-gated workspace tools. It now publishes a TUI-first `agent` executable that opens a terminal dashboard by default, while preserving command-line fallback commands for scripts. It also includes an early localhost server and static web UI layer over the same storage/runtime concepts.

## Requirements

- Visual Studio Community 2022 or .NET SDK 6.0+
- No Node.js, npm, Python, Docker, or global package installation
- The product target is restricted corporate Windows, but the code should remain buildable on macOS/Linux during development.

## Project Layout

- `src/Agent.Core`: domain-level placeholders for configuration, app-data paths, and workspace selection
- `src/Agent.Storage`: local configuration and append-only JSONL storage
- `src/Agent.Tools`: workspace-safe read-only file tools
- `src/Agent.Cli`: command-line fallback and slash-command chat implementation
- `src/Agent.Tui`: primary terminal UI executable and command dispatcher
- `src/Agent.Server`: loopback-only localhost API and static web UI
- `tests/Agent.Tests`: dependency-free smoke checks for the skeleton
- `docs`: migration blueprint and implementation plan

## Build

```powershell
dotnet build Agent.sln
```

The repository includes `NuGet.config` with package sources cleared because Phase 1 has no external dependencies.

Equivalent scripts:

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
```

```cmd
scripts\build.cmd
scripts\test.cmd
```

```sh
scripts/build.sh
scripts/test.sh
```

Building from source requires the .NET SDK. The published `agent.exe` does not require dotnet on the target machine.

## Publish

Recommended publish path:

```powershell
.\scripts\publish.ps1 -RuntimeIdentifier win-x64 -NuGetSource https://api.nuget.org/v3/index.json
.\scripts\package.ps1 -RuntimeIdentifier win-x64
```

The publish script produces a self-contained Windows x64 executable named `agent.exe` under `publish/win-x64/`. Running `agent.exe` with no arguments opens the TUI dashboard. Passing commands such as `chat`, `status`, `configure`, or `server` uses the command dispatcher. On a machine without the required .NET runtime packs already available, publish may require an internal/offline package source prepared by the environment.

Equivalent scripts:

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

Package outputs are written to `dist/`, including `agent-win-x64.exe`, `agent-win-x64.zip`, and `agent-win-x64.sha256`. The repository keeps `agent-win-x64.zip` only. The zip contains only the self-contained `agent.exe`; the direct `.exe`, checksum, and `publish/` output are local build artifacts.

For user-level Windows installation and uninstall steps, see `docs/INSTALL.md`.

## Run

```powershell
dotnet run --project src/Agent.Tui
dotnet run --project src/Agent.Tui -- tui --workspace .
dotnet run --project src/Agent.Tui -- --help
dotnet run --project src/Agent.Tui -- version
dotnet run --project src/Agent.Tui -- status
dotnet run --project src/Agent.Tui -- configure --init
dotnet run --project src/Agent.Tui -- configure --api-base-url https://api.example.com/v1 --api-key-env LOCAL_AGENT_API_KEY --model corporate-model
dotnet run --project src/Agent.Tui -- chat --workspace .
dotnet run --project src/Agent.Tui -- chat --workspace . --resume last
dotnet run --project src/Agent.Tui -- sessions --workspace .
dotnet run --project src/Agent.Tui -- resume <sessionId>
dotnet run --project src/Agent.Tui -- chat --workspace . --resume <sessionId> --branch <entryId>
dotnet run --project src/Agent.Tui -- propose-patch --workspace . --path README.md --content "replacement text"
dotnet run --project src/Agent.Tui -- diff --workspace .
dotnet run --project src/Agent.Tui -- approve <id> --workspace .
dotnet run --project src/Agent.Tui -- reject <id> --workspace .
dotnet run --project src/Agent.Tui -- server --workspace <absolute-workspace-path> --listen http://127.0.0.1:5057
```

`scripts/run.*` first tries the published self-contained binary, so it works without dotnet after publishing. If no published binary exists, it falls back to `dotnet run --project src/Agent.Tui` for development.

The TUI shows workspace/config status, sessions, chat transcript, runtime activity, pending approvals, and selected diffs. It displays observable agent steps such as turn start, tool loop iterations, tool calls, tool results, approval waits, and final stop reasons. It does not display hidden model chain-of-thought.

`chat` starts an interactive CLI session with `/help`, `/status`, and `/quit`. It streams assistant text from the configured OpenAI-compatible `/v1/chat/completions` endpoint and records session events as local JSONL. Use `chat --workspace . --resume last` to continue the latest session for a workspace. `configure --init` writes a default local JSON config file. Model configuration stores the API base URL, API-key environment variable name, and default model; it does not store API keys.

Phase 5 includes read-only file tool primitives for list/read/search. They are constrained to the selected workspace root, deny traversal outside that root, skip symlink/reparse paths, enforce size/output limits, and ignore common heavy service directories. They are not wired into model tool execution yet.

Phase 6 includes patch proposal generation. `propose-patch` validates the target path, creates a unified diff, and stores a pending approval record locally. It does not modify files. Use `diff` or chat `/diff` to review pending proposals.

Phase 7 includes explicit approval gates. `approve <id>` revalidates the workspace path and baseline file hash before applying the stored replacement patch. `reject <id>` marks a pending request rejected. Approval ids are single-use and all approval/rejection outcomes are written to the local audit log.

Phase 8 includes AGENTS.md and lightweight resource loading. The agent loads app-data `AGENTS.md` first, then workspace-root `AGENTS.md`. Skills are loaded from `<app-data>/skills` and `<workspace>/.agent/skills`; prompts are loaded from `<app-data>/prompts` and `<workspace>/.agent/prompts`. In chat, use `/skills`, `/skill <name>`, `/prompts`, and `/prompt <name> key=value`.

Phase 9 includes branchable session storage. User and assistant messages are appended as entries with `entryId` and `parentEntryId`, allowing context reconstruction from any branch point. Use `sessions`, `resume <sessionId>`, `chat --resume <sessionId>`, `chat --branch <entryId>`, and chat slash commands `/sessions`, `/new`, `/resume <id>`, `/branch <entryId>`.

The server is loopback-only and prints a per-run API token. API requests must pass the token through `X-Local-Agent-Token` or `Authorization: Bearer <token>`. The static UI is served by `Agent.Server`; the CLI remains the primary MVP surface.

Local app data paths are resolved through .NET runtime APIs so they map to `%LOCALAPPDATA%\LocalCodingAgent` on Windows and the platform-local equivalent on macOS/Linux.

For sandboxed development environments, set `LOCAL_CODING_AGENT_HOME` to a writable directory to override the default app-data root.
