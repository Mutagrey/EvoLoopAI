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
dotnet run --project src/Agent.Cli -- propose-patch --workspace . --path README.md --content "replacement text"
dotnet run --project src/Agent.Cli -- diff --workspace .
```

`chat` starts an interactive CLI session with `/help`, `/status`, and `/quit`. It streams assistant text from the configured OpenAI-compatible `/v1/chat/completions` endpoint and records session events as local JSONL. It does not execute tools or modify files. `configure --init` writes a default local JSON config file. Model configuration stores the API base URL, API-key environment variable name, and default model; it does not store API keys.

Phase 5 includes read-only file tool primitives for list/read/search. They are constrained to the selected workspace root, deny traversal outside that root, skip symlink/reparse paths, enforce size/output limits, and ignore common heavy service directories. They are not wired into model tool execution yet.

Phase 6 includes patch proposal generation. `propose-patch` validates the target path, creates a unified diff, and stores a pending approval record locally. It does not modify files. Use `diff` or chat `/diff` to review pending proposals.

Local app data paths are resolved through .NET runtime APIs so they map to `%LOCALAPPDATA%\LocalCodingAgent` on Windows and the platform-local equivalent on macOS/Linux.

For sandboxed development environments, set `LOCAL_CODING_AGENT_HOME` to a writable directory to override the default app-data root.
