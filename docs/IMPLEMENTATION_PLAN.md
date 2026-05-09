# Implementation Plan

## Phase 0: Repository Cleanup And Documentation

| Item | Details |
| --- | --- |
| Goal | Establish architecture docs and confirm constraints before code exists. |
| Files likely created | `docs/PI_ARCHITECTURE_REVIEW.md`, `docs/CSHARP_AGENT_BLUEPRINT.md`, `docs/MVP_SCOPE.md`, `docs/SECURITY_MODEL.md`, `docs/IMPLEMENTATION_PLAN.md` |
| Implementation notes | Do not scaffold projects yet. Keep docs explicit about Pi concepts preserved, redesigned, and discarded. |
| Validation checklist | Exactly the five requested docs exist; no source projects exist; docs mention CLI-first MVP, JSON storage, workspace safety, approvals, no Node/npm/Python/Docker. |
| Risks | Overdesigning before implementation; accidentally copying Pi's Node-specific architecture. |

## Phase 1: Solution Skeleton

| Item | Details |
| --- | --- |
| Goal | Create a small .NET solution with only projects needed for CLI MVP. |
| Files likely created | `Agent.sln`, `src/Agent.Core`, `src/Agent.Storage`, `src/Agent.Tools`, `src/Agent.Cli`, `tests/Agent.Tests` |
| Implementation notes | Use .NET built-ins and minimal package references. Do not add server/frontend yet. |
| Validation checklist | Solution opens in Visual Studio Community 2022; `dotnet build` succeeds; no external runtime dependency is introduced. |
| Risks | Pulling in unnecessary packages; creating web/server projects too early. |

## Phase 2: Config And Storage

| Item | Details |
| --- | --- |
| Goal | Implement local user config and basic JSON/JSONL repositories. |
| Files likely created | `Agent.Storage/ConfigStore`, `Agent.Storage/JsonlSessionStore`, `Agent.Storage/AuditLog`, `Agent.Core/Configuration` |
| Implementation notes | Default storage root is `%LOCALAPPDATA%\LocalCodingAgent`. Use atomic replace for config and append-only JSONL for sessions/audit. |
| Validation checklist | Config can be created/read/updated; invalid JSON reports clear error; session/audit append works; tests cover schema versioning. |
| Risks | Corrupt writes, unclear migration strategy, leaking secrets into config. |

## Phase 3: Model Client

| Item | Details |
| --- | --- |
| Goal | Add OpenAI-compatible `/v1/chat/completions` streaming client. |
| Files likely created | `Agent.Core/Models`, `Agent.Core/Runtime/IModelClient`, `Agent.Storage/ModelConfig`, `Agent.Cli/configure command` |
| Implementation notes | Use `HttpClient`; read API key from configured environment variable; parse streaming text and tool-call deltas; no provider SDK. |
| Validation checklist | Mock streaming endpoint test passes; non-2xx returns assistant error; cancellation works; headers are redacted in logs. |
| Risks | Provider-specific streaming differences; malformed tool JSON; corporate TLS/proxy behavior. |

## Phase 4: CLI Chat Loop

| Item | Details |
| --- | --- |
| Goal | Provide interactive `agent chat --workspace <path>` with streaming assistant output. |
| Files likely created | `Agent.Cli/Program`, `Agent.Cli/InteractiveChat`, `Agent.Core/Runtime/AgentRuntime`, `Agent.Core/Messages` |
| Implementation notes | Keep console UI simple. Runtime emits typed events; CLI subscribes and renders text. |
| Validation checklist | User prompt streams response; session records user and assistant messages; `/help`, `/status`, `/quit` work. |
| Risks | Blocking console input during streaming; poor cancellation behavior; mixing UI logic into core. |

## Phase 5: Workspace-Safe Read/List/Search Tools

| Item | Details |
| --- | --- |
| Goal | Add read-only tools constrained to workspace root. |
| Files likely created | `Agent.Core/Workspaces`, `Agent.Tools/Files/ListFilesTool`, `ReadFileTool`, `SearchFilesTool` |
| Implementation notes | Use canonical path checks. Use .NET directory/file APIs. Respect size limits and ignore known heavy/sensitive paths. |
| Validation checklist | Reads inside workspace succeed; traversal outside root is denied; symlink/reparse behavior is tested; output truncates. |
| Risks | Windows path edge cases; reparse point escapes; slow recursive search on large repos. |

## Phase 6: Diff Proposal Workflow

| Item | Details |
| --- | --- |
| Goal | Let the model create diff-backed file changes according to approval mode. |
| Files likely created | `Agent.Tools/Patches/PatchProposalService`, `Agent.Core/Approvals/ApprovalRequest`, `Agent.Cli/DiffCommand` |
| Implementation notes | `Balanced` writes validate paths, generate diffs, apply normal text edits, and audit. `ApprovalFirst` creates pending approvals without writing. |
| Validation checklist | Balanced write applies with audit; ApprovalFirst proposal creates approval; `/diff` shows it; target outside workspace is denied. |
| Risks | Patch format ambiguity; diffs that cannot apply cleanly; generated patches too large for review. |

## Phase 7: Approval Gates

| Item | Details |
| --- | --- |
| Goal | Implement explicit approval/rejection, approved patch application, and approved shell execution. |
| Files likely created | `Agent.Core/Approvals`, `Agent.Storage/ApprovalStore`, `Agent.Tools/Patches/ApprovedPatchApplier`, `Agent.Cli/ApproveRejectCommands` |
| Implementation notes | Approval ids are single-use. Revalidate baseline, command policy, and workspace policy before apply/execute. Audit every decision and outcome. |
| Validation checklist | `/approve <id>` applies patch or executes approved shell; `/reject <id>` prevents apply; stale patch fails safely; audit events are written. |
| Risks | Applying stale diffs; race conditions; unclear user feedback after failed apply. |

## Phase 8: AGENTS.md And Skills/Prompts

| Item | Details |
| --- | --- |
| Goal | Add project instructions and lightweight skills/prompts system. |
| Files likely created | `Agent.Storage/ResourceLoader`, `Agent.Core/Context/AgentsInstructions`, `SkillManifest`, `PromptTemplate` |
| Implementation notes | Load global/project AGENTS.md plus `.pi/SYSTEM.md`, `.pi/APPEND_SYSTEM.md`, `.agent/.pi` skills, and `.agent/.pi` prompts. Include skill metadata in an EvoLoop-native system prompt. `/skill <name>` injects full skill content. |
| Validation checklist | AGENTS.md order is deterministic; `.pi` system append/override works; `/skills` lists resources; prompt template expansion works; malformed skill reports warning. |
| Risks | Prompt injection from repo instructions; path escape through skill references; context bloat. |

## Phase 9: Session Tree

| Item | Details |
| --- | --- |
| Goal | Make branchable sessions first-class. |
| Files likely created | `Agent.Core/Sessions/SessionTree`, `Agent.Storage/JsonlSessionStore`, `Agent.Cli/SessionCommands` |
| Implementation notes | Entries have `entryId` and `parentEntryId`; active leaf determines model context. Keep append-only storage. |
| Validation checklist | `/sessions`, `/resume <id>`, `/new`, and `/branch <entryId>` work; branch context reconstruction is tested. |
| Risks | Confusing UX; broken parent chains; migration if storage shape was too simple earlier. |

## Phase 10: Localhost Server

| Item | Details |
| --- | --- |
| Goal | Add optional ASP.NET Core Minimal API over the same runtime. |
| Files likely created | `src/Agent.Server`, `Agent.Server/Api`, `Agent.Server/RuntimeHost` |
| Implementation notes | Bind loopback only. Require per-run token. Expose sessions, chat, events, approvals, status. |
| Validation checklist | Server refuses non-loopback binding; token required; CLI and server share storage/runtime behavior. |
| Risks | Accidentally exposing API on LAN; duplicated runtime logic; long-running session lifecycle bugs. |

## Phase 10a: Offline Vendor Bundle

| Item | Details |
| --- | --- |
| Goal | Provide offline helper tools and web assets without runtime downloads. |
| Files likely created | `vendor/manifest.json`, `vendor/THIRD_PARTY_NOTICES.md`, `vendor/tools/<rid>`, `vendor/web` |
| Implementation notes | Resolve configured tool path first, bundled tool second, PATH third, then built-in fallback. Record source URL, version, license, and SHA256 for each vendored asset. |
| Validation checklist | Resolver finds bundled tools when present; missing tools fall back cleanly; web UI uses vendored markdown/sanitizer/highlighter with plain text fallback. |
| Risks | Binary size, stale third-party assets, platform coverage gaps. |

## Phase 11: Static Web UI

| Item | Details |
| --- | --- |
| Goal | Add simple static chat UI served by `Agent.Server`. |
| Files likely created | `src/Agent.Server/wwwroot/index.html`, `app.css`, `app.js` |
| Implementation notes | No npm, no bundler, no React. Use server as source of truth. Display chat, streaming, approvals, and diffs. |
| Validation checklist | Browser can chat through localhost; pending approvals display; diff approve/reject works; refresh preserves session. |
| Risks | Recreating a SPA framework manually; CORS/token mistakes; divergent UX from CLI. |

## Phase 12: Self-Contained Exe Publish

| Item | Details |
| --- | --- |
| Goal | Produce self-contained Windows executable. |
| Files likely created | `publish` settings, documentation updates, optional `.pubxml` |
| Implementation notes | Use `dotnet publish` self-contained for `win-x64`; consider single-file publish. |
| Validation checklist | Published exe runs on clean Windows user profile with no admin rights; config path resolves correctly. |
| Risks | Antivirus false positives; missing runtime files; large binary size. |

## Phase 13: Install Script / PATH Setup

| Item | Details |
| --- | --- |
| Goal | Add user-level install script that can add agent to PATH without admin rights. |
| Files likely created | `scripts/install-user.ps1`, `docs/INSTALL.md` |
| Implementation notes | Copy exe under user-local application directory. Update user PATH only. Provide uninstall instructions. |
| Validation checklist | Script works in non-admin PowerShell; PATH change is user-scoped; uninstall removes files safely. |
| Risks | Corporate PowerShell execution policy; PATH length; accidental machine-level changes. |

## Phase 14: Hardening And Tests

| Item | Details |
| --- | --- |
| Goal | Make the MVP reliable and defensible under corporate restrictions. |
| Files likely created | Expanded `Agent.Tests`, security regression tests, troubleshooting docs |
| Implementation notes | Add path traversal tests, symlink/reparse tests, redaction tests, approval lifecycle tests, model client mock tests. |
| Validation checklist | Tests cover dangerous path cases; denied operations audit correctly; no secret appears in session/audit fixtures. |
| Risks | Platform-specific filesystem behavior; incomplete secret detection; slow tests on corporate machines. |

## Phase 15: TUI-First UX

| Item | Details |
| --- | --- |
| Goal | Make `agent` open a terminal dashboard by default while preserving command-line fallback commands. |
| Files likely created | `src/Agent.Tui`, `docs/TUI.md`, vendored NuGet packages under `vendor/nuget` |
| Implementation notes | Keep `Agent.Cli` as `agent-cli` fallback. `Agent.Tui` owns `Terminal.Gui`, opens the TUI with no args, and dispatches `chat/status/configure/server` commands when args are provided. |
| Validation checklist | `agent` opens TUI; `agent --help` prints CLI usage; `agent chat --workspace . --resume last` works; build and smoke runner pass without network package restore. |
| Risks | Terminal quirks on corporate Windows terminals; duplicating chat loop logic between CLI and TUI. |

## Phase 16: Runtime Observability

| Item | Details |
| --- | --- |
| Goal | Make agent progress and stopping behavior explicit to TUI, CLI, and web layers. |
| Files likely created | `Agent.Core/Runtime/AgentRuntimeOptions`, expanded `AgentRuntimeEvent` records |
| Implementation notes | Replace hardcoded tool-loop limit with mode-specific budgets. Emit turn start, loop iteration, approval-created, and stop-reason events. |
| Validation checklist | TUI activity panel shows tool calls/results and stop reasons; pending approvals stop the current turn visibly; loop-limit failures are explicit. |
| Risks | Too much activity noise; incomplete stop reason mapping for provider errors. |

## Phase 17: Documentation Sync

| Item | Details |
| --- | --- |
| Goal | Keep README, install, MVP scope, implementation plan, and offline dependency docs aligned with the TUI-first product. |
| Files likely created | `docs/TUI.md` |
| Implementation notes | Document vendored NuGet restore, TUI first-run flow, CLI fallback commands, and self-contained publish behavior. |
| Validation checklist | Docs mention `Agent.Tui` as primary executable and no longer tell users to publish `Agent.Cli` as `agent.exe`. |
| Risks | Confusing old CLI examples remain in docs. |

## Sequencing Rules

- Do not build web UI before CLI read/propose/approve works.
- Do not add unrestricted shell execution; shell must pass command policy and approval mode checks.
- Do not add extension/package systems before the MVP is accepted.
- Do not add dependencies unless a .NET built-in cannot reasonably satisfy the requirement.
- Keep storage readable and migration-friendly from the start.
