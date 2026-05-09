# C# Agent Blueprint

## Design Goals

The new agent should be a local-first C#/.NET coding agent for restricted corporate Windows machines. It should borrow Pi's architectural ideas while deliberately redesigning implementation details for .NET, safety, and offline-friendly development.

Primary goals:

- CLI-first workflow
- Shared core runtime reused by CLI and optional web server
- OpenAI-compatible corporate API support
- Local JSON storage first
- Workspace-safe tools
- Diff-backed write workflow with `Balanced`, `ApprovalFirst`, `ReadOnly`, and `DangerFullAccess` modes
- Secret redaction before model calls
- No Node.js, npm, Python, Docker, or admin rights
- Optional vendored offline helper tools and browser libraries with built-in fallbacks
- Self-contained Windows `.exe`

## Proposed Solution Structure

| Project | Type | Responsibility |
| --- | --- | --- |
| `Agent.Core` | Class library | Domain models, agent runtime, message/session abstractions, approvals, workspace safety contracts |
| `Agent.Storage` | Class library | JSON/JSONL persistence for config, sessions, skills, approvals, audit logs |
| `Agent.Tools` | Class library | Built-in workspace-safe tools and patch proposal/apply services |
| `Agent.Cli` | Console app | Command-line fallback, slash commands, model configuration, approval UX |
| `Agent.Tui` | Console app | Primary terminal dashboard and `agent` command dispatcher |
| `Agent.Server` | ASP.NET Core app | Localhost Minimal API, static frontend hosting, optional model proxy |
| `Agent.Frontend` | Static assets | Plain HTML/CSS/JS chat UI served by `Agent.Server` |
| `Agent.Tests` | Test project | Unit and integration tests for core, storage, tools, safety |

The first implementation should create only the projects needed for the CLI MVP. The server and frontend should be added after CLI behavior is stable.

## Namespace Responsibilities

Recommended namespaces:

| Namespace | Responsibility |
| --- | --- |
| `Agent.Core.Messages` | User, assistant, tool call, tool result, system/context messages |
| `Agent.Core.Runtime` | Agent loop, turn orchestration, event stream, cancellation |
| `Agent.Core.Models` | Model/provider configuration and model client contracts |
| `Agent.Core.Tools` | Tool abstractions, registry, schemas, tool events |
| `Agent.Core.Sessions` | Session tree, branch model, transcript reconstruction |
| `Agent.Core.Approvals` | Approval requests, decisions, policy, lifecycle |
| `Agent.Core.Workspaces` | Workspace root, path resolution, safety policy |
| `Agent.Core.Redaction` | Secret detection and context redaction |
| `Agent.Storage.Json` | JSON file repositories and atomic writes |
| `Agent.Tools.Files` | Read/list/search implementation |
| `Agent.Tools.Patches` | Patch proposal, diff rendering, approved apply |
| `Agent.Cli.Commands` | Slash commands and command dispatch |
| `Agent.Server.Api` | Minimal API endpoints |

## Core Domain Models

Keep models simple and serializable with `System.Text.Json`.

| Model | Purpose |
| --- | --- |
| `AgentMessage` | Base persisted/runtime message record |
| `UserMessage` | User text and optional attachments later |
| `AssistantMessage` | Streamed assistant content, tool calls, model metadata, stop reason |
| `ToolCall` | Model-requested tool name, id, JSON arguments |
| `ToolResultMessage` | Tool result visible to model and UI |
| `SessionHeader` | Session id, created time, workspace root, parent session |
| `SessionEntry` | Append-only tree entry with id, parent id, timestamp, entry type |
| `SessionState` | Current leaf id and reconstructed branch context |
| `ToolDefinition` | Tool name, description, parameter schema, required approval policy |
| `ToolExecutionResult` | Tool output, structured details, error flag |
| `ApprovalRequest` | Proposed operation, diff/command, risk level, status |
| `ApprovalMode` | Runtime permission posture: `ReadOnly`, `Balanced`, `ApprovalFirst`, or `DangerFullAccess` |
| `ExecutionMode` | Turn intent: `Run`, `Plan`, or `Review` |
| `ApprovalDecision` | Approved/rejected decision, timestamp, actor, reason |
| `WorkspaceRoot` | Canonical root path and safety settings |
| `ModelConfig` | Provider name, base URL, model id, headers, compatibility flags |
| `AuditEvent` | Append-only security and operations log event |

## Service Abstractions

Use interfaces at boundaries where tests and later UI layers benefit. Avoid excessive abstraction inside simple logic.

| Service | Responsibility |
| --- | --- |
| `IAgentRuntime` | Execute prompts and continuations, emit runtime events |
| `IModelClient` | Stream OpenAI-compatible responses from a configured model |
| `IToolRegistry` | Register and resolve available tools |
| `IToolExecutor` | Validate and execute tool calls through approval policy |
| `IWorkspacePolicy` | Enforce workspace root, path, symlink, and operation rules |
| `IPatchService` | Build, validate, preview, and apply patches |
| `IApprovalStore` | Persist approval requests and decisions |
| `ISessionStore` | Append session entries and reconstruct branches |
| `IConfigStore` | Load and save user/workspace config |
| `ISkillStore` | Discover and load skills/prompts |
| `ISecretRedactor` | Redact secrets from context before model calls |
| `IAuditLog` | Append security-relevant events |

## Agent Runtime Design

The runtime should follow Pi's evented loop but apply stricter policies.

Runtime flow:

1. CLI sends a user message to `AgentRuntime`.
2. Runtime appends the user message to the active session branch.
3. Runtime builds model context from session branch, AGENTS.md, skills list, pending approvals, and active tool definitions.
4. Runtime redacts secrets before the model call.
5. `IModelClient` streams assistant deltas and tool call deltas.
6. Runtime emits typed events for UI and storage subscribers.
7. When tool calls are complete, runtime validates each tool request.
8. Read/search/list tools may execute immediately if policy allows.
9. In `Balanced`, normal workspace text edits apply immediately after diff generation and audit.
10. In `ApprovalFirst`, writes become approval requests and return a pending-approval tool result.
11. Shell/git/destructive/network-sensitive requests become approval requests unless `DangerFullAccess` is explicitly active.
12. Approved patch or shell applications are executed by `Agent.Tools`, audited, and appended as tool results.

Differences from Pi:

- Tool approval is core behavior, not an extension.
- File mutation is not performed during the model-initiated tool call.
- Shell execution is proposal-only in `Balanced` and `ApprovalFirst`; explicit `DangerFullAccess` may execute supported shell commands after command policy checks.
- Redaction is mandatory before every model request.

## OpenAI-Compatible Client Design

MVP target: `/v1/chat/completions` with streaming.

Configuration fields:

| Field | Meaning |
| --- | --- |
| `provider` | Logical provider name, for example `corporate-openai` |
| `baseUrl` | Corporate OpenAI-compatible base URL |
| `model` | Model/deployment id |
| `apiKeyEnvironmentVariable` | Environment variable to read at runtime |
| `apiKeyFile` | Optional user-local protected secret file |
| `headers` | Optional static headers, with secret redaction in logs |
| `supportsTools` | Whether to send tool definitions |
| `supportsStreamingUsage` | Whether streaming usage is expected |
| `systemRole` | `system` by default; `developer` only if explicitly configured |
| `maxOutputTokens` | Request output cap |

The client should:

- Use `HttpClient`.
- Stream server-sent chunks without buffering whole responses.
- Parse text deltas and tool call deltas.
- Treat non-2xx responses as assistant error messages.
- Support cancellation.
- Redact request/response headers in logs.
- Avoid provider SDKs in MVP.

Postponed:

- Responses API
- OAuth flows
- many-provider registry
- provider-specific billing/cost tracking
- image attachments

## Local Proxy Design

Proxy mode belongs in `Agent.Server`, not `Agent.Core`.

Purpose:

- Keep API keys out of browser JavaScript.
- Avoid browser CORS limitations.
- Let static frontend call localhost only.

Rules:

- Bind only to `127.0.0.1` and optionally `[::1]`.
- Use a random per-run UI token.
- Do not listen on LAN interfaces.
- Do not persist proxy request bodies unless explicitly debugging with redaction.
- Apply the same redaction and audit policy as CLI model calls.
- Disable proxy endpoint unless server mode is explicitly enabled.

Suggested endpoints later:

| Endpoint | Purpose |
| --- | --- |
| `POST /api/chat` | Start a model turn |
| `GET /api/events/{sessionId}` | Stream runtime events to browser |
| `POST /api/approvals/{id}/approve` | Approve pending operation |
| `POST /api/approvals/{id}/reject` | Reject pending operation |
| `POST /api/proxy/chat/completions` | Optional local model proxy |

## CLI Design

The TUI-first `agent` executable is the primary product, with CLI commands preserved for scripts and fallback workflows.

Startup modes:

| Command | Purpose |
| --- | --- |
| `agent` | Open the terminal dashboard |
| `agent tui --workspace <path>` | Open the terminal dashboard explicitly |
| `agent chat --workspace <path> [--approval <mode>] [--mode <mode>]` | Start interactive chat in a workspace |
| `agent chat --workspace <path> --resume last` | Resume the latest session for a workspace |
| `agent chat --session <id>` | Resume a session |
| `agent status --workspace <path>` | Show config, active session, pending approvals |
| `agent sessions --workspace <path>` | List sessions for workspace |
| `agent configure` | Create or update user config interactively |

Interactive slash commands:

| Command | Purpose |
| --- | --- |
| `/help` | Show command list |
| `/status` | Show workspace, model, session, pending approvals |
| `/diff` | Show pending patch proposals |
| `/approve <id>` | Approve and apply a pending patch or command proposal |
| `/reject <id>` | Reject a pending approval request |
| `/sessions` | List sessions |
| `/resume <id>` | Resume session |
| `/new` | Start new session |
| `/branch <entryId>` | Continue from earlier session entry |
| `/skills` | List discovered skills/prompts |
| `/reload` | Reload config, AGENTS.md, skills, prompts |
| `/quit` | Exit |

## ASP.NET Core Minimal API Design

`Agent.Server` should be a thin host around the same runtime:

- Resolve workspace and session from request.
- Reuse `Agent.Core`, `Agent.Storage`, and `Agent.Tools`.
- Expose runtime events as server-sent events or long-polling.
- Serve static assets from embedded or copied `wwwroot`.
- Require localhost token on mutating endpoints.

The server should not own a second session format, separate config model, or browser-only tool implementation.

## Static Frontend Design

Frontend constraints:

- Plain HTML/CSS/JS only.
- No npm.
- No bundler.
- No React/Vite.
- Vendor any JS/CSS library manually only if absolutely necessary.

MVP web UI later:

- Chat transcript
- Input box
- Runtime streaming display
- Pending approvals list
- Diff viewer using preformatted unified diff
- Session selector
- Settings display

Canonical state remains server-side JSON files.

## Tool Registry Design

Tool registry responsibilities:

- Store tool definitions.
- Expose only active tools to the model.
- Provide JSON schema-like parameter metadata.
- Validate model arguments.
- Enforce per-tool approval policy.
- Emit audit events.

Initial tools:

| Tool | Mode | Behavior |
| --- | --- | --- |
| `list_files` | Read-only | Lists workspace files with limits and ignores |
| `read_file` | Read-only | Reads bounded text ranges |
| `search_files` | Read-only | Searches file contents with bounded output |
| `propose_patch` | Approval required | Creates an approval request with unified diff |
| `apply_approved_patch` | User-only/internal | Applies a previously approved patch |
| `propose_shell_command` | Approval required | Records proposed command; execution postponed or gated |

The model should not receive `apply_approved_patch` as a normal callable tool. The user approval flow invokes it.

## Workspace Boundary Model

Workspace safety must be enforced in code:

- User selects a single workspace root.
- Root is canonicalized at startup.
- All tool paths are resolved relative to that root unless explicitly allowed.
- Absolute paths are rejected unless they are inside the root after canonicalization.
- `..` traversal is rejected if final path escapes root.
- Symlinks/reparse points are denied by default unless the resolved target remains inside root.
- Hidden/system/binary/large files can be denied or truncated by policy.

Prompt instructions are not a security boundary. The workspace policy service is.

## AGENTS.md Discovery And Merge Rules

Recommended C# rules:

1. Load global instructions from `%LOCALAPPDATA%\LocalCodingAgent\AGENTS.md` if present.
2. Walk from workspace root to the current working directory, loading `AGENTS.md` at each level.
3. For each file, preserve source path and order.
4. Merge by concatenation from broadest to narrowest.
5. Later/narrower instructions can add constraints but should not silently delete earlier constraints.
6. If conflicting instructions are detected heuristically, surface them in `/status`.
7. Do not load `CLAUDE.md` in MVP unless explicitly configured, to keep behavior clear.

## Skills And Prompts Loading Model

Skills:

- User skills live under `%LOCALAPPDATA%\LocalCodingAgent\skills`.
- Project skills live under `.agent\skills`.
- A skill is a directory containing `SKILL.md`.
- Frontmatter requires `name` and `description`.
- Only skill metadata is included in the system prompt.
- Full skill content is loaded by `read_file` or by `/skill <name>`.

Prompts:

- User prompts live under `%LOCALAPPDATA%\LocalCodingAgent\prompts`.
- Project prompts live under `.agent\prompts`.
- Markdown filename becomes slash command name.
- Frontmatter description is optional.
- Arguments are simple positional text substitution.

Discard for MVP:

- npm/git packages
- TypeScript extensions
- dynamic executable skill install steps

## JSON Storage Model

Default root:

- `%LOCALAPPDATA%\LocalCodingAgent`

Suggested layout:

| Path | Purpose |
| --- | --- |
| `config.json` | User-level defaults |
| `workspaces/<hash>/workspace.json` | Workspace metadata |
| `sessions/<workspaceHash>/<sessionId>.jsonl` | Append-only session tree |
| `approvals/<workspaceHash>/<sessionId>.jsonl` | Approval requests and decisions |
| `audit/<yyyy-mm-dd>.jsonl` | Audit log |
| `skills/` | User skills |
| `prompts/` | User prompt templates |
| `secrets.json` | Optional protected secret references, not preferred |

Storage rules:

- Prefer append-only JSONL for sessions, approvals, and audit.
- Use atomic replace for config writes.
- Use file locks for concurrent write-sensitive files.
- Keep secrets out of sessions and audit logs.
- Keep schema versions in all persisted documents.

## Logging And Audit Model

Audit all security-relevant operations:

- Model request started/completed/failed, with redacted metadata only
- Tool call requested
- Workspace path allowed/denied
- Patch proposed
- Approval approved/rejected
- Patch applied
- Shell command proposed/executed/rejected
- Server started/stopped
- Proxy request made

Audit entries should be local JSONL. They should include timestamps, session id, workspace id, event type, sanitized details, and outcome.

## Future Extension Points

Add later only after MVP is stable:

- Additional model APIs
- External editor integration
- Web UI
- Server-side event streaming
- Import/export session HTML
- Compaction
- Branch summaries
- Skill-pack distribution
- Optional local command execution with approvals
- MCP-style bridges if corporate policy allows
- Rich diff viewer
- Attachment/image support
