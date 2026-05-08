# Local Coding Agent

Minimal .NET solution skeleton for a CLI-first, local-first coding agent inspired by Pi's architecture.

This phase intentionally includes no model calls, no tools, no patching workflow, no ASP.NET server, and no web UI.

## Requirements

- Visual Studio Community 2022 or .NET SDK 6.0+
- No Node.js, npm, Python, Docker, or global package installation
- The product target is restricted corporate Windows, but the code should remain buildable on macOS/Linux during development.

## Project Layout

- `src/Agent.Core`: domain-level placeholders for configuration, app-data paths, and workspace selection
- `src/Agent.Storage`: local configuration and append-only JSONL storage
- `src/Agent.Tools`: workspace-safe read-only file tools
- `src/Agent.Cli`: basic command-line entry point
- `tests/Agent.Tests`: dependency-free smoke checks for the skeleton
- `docs`: migration blueprint and implementation plan

## Build

```powershell
dotnet build Agent.sln
```

The repository includes `NuGet.config` with package sources cleared because Phase 1 has no external dependencies.

## Run

```powershell
dotnet run --project src/Agent.Cli -- --help
dotnet run --project src/Agent.Cli -- status
dotnet run --project src/Agent.Cli -- configure --init
dotnet run --project src/Agent.Cli -- configure --api-base-url https://api.example.com/v1 --api-key-env LOCAL_AGENT_API_KEY --model corporate-model
dotnet run --project src/Agent.Cli -- chat --workspace .
dotnet run --project src/Agent.Cli -- sessions --workspace .
dotnet run --project src/Agent.Cli -- resume <sessionId>
dotnet run --project src/Agent.Cli -- chat --workspace . --resume <sessionId> --branch <entryId>
dotnet run --project src/Agent.Cli -- propose-patch --workspace . --path README.md --content "replacement text"
dotnet run --project src/Agent.Cli -- diff --workspace .
dotnet run --project src/Agent.Cli -- approve <id> --workspace .
dotnet run --project src/Agent.Cli -- reject <id> --workspace .
```

`chat` starts an interactive CLI session with `/help`, `/status`, and `/quit`. It streams assistant text from the configured OpenAI-compatible `/v1/chat/completions` endpoint and records session events as local JSONL. It does not execute tools or modify files. `configure --init` writes a default local JSON config file. Model configuration stores the API base URL, API-key environment variable name, and default model; it does not store API keys.

Phase 5 includes read-only file tool primitives for list/read/search. They are constrained to the selected workspace root, deny traversal outside that root, skip symlink/reparse paths, enforce size/output limits, and ignore common heavy service directories. They are not wired into model tool execution yet.

Phase 6 includes patch proposal generation. `propose-patch` validates the target path, creates a unified diff, and stores a pending approval record locally. It does not modify files. Use `diff` or chat `/diff` to review pending proposals.

Phase 7 includes explicit approval gates. `approve <id>` revalidates the workspace path and baseline file hash before applying the stored replacement patch. `reject <id>` marks a pending request rejected. Approval ids are single-use and all approval/rejection outcomes are written to the local audit log.

Phase 8 includes AGENTS.md and lightweight resource loading. The agent loads app-data `AGENTS.md` first, then workspace-root `AGENTS.md`. Skills are loaded from `<app-data>/skills` and `<workspace>/.agent/skills`; prompts are loaded from `<app-data>/prompts` and `<workspace>/.agent/prompts`. In chat, use `/skills`, `/skill <name>`, `/prompts`, and `/prompt <name> key=value`.

Phase 9 includes branchable session storage. User and assistant messages are appended as entries with `entryId` and `parentEntryId`, allowing context reconstruction from any branch point. Use `sessions`, `resume <sessionId>`, `chat --resume <sessionId>`, `chat --branch <entryId>`, and chat slash commands `/sessions`, `/new`, `/resume <id>`, `/branch <entryId>`.

Local app data paths are resolved through .NET runtime APIs so they map to `%LOCALAPPDATA%\LocalCodingAgent` on Windows and the platform-local equivalent on macOS/Linux.

For sandboxed development environments, set `LOCAL_CODING_AGENT_HOME` to a writable directory to override the default app-data root.
