# MVP Scope

## MVP Goals

The MVP is a CLI-first local coding agent that can safely inspect a selected workspace, talk to an OpenAI-compatible corporate API, use approved workspace tools, and apply normal text edits according to the selected approval mode.

Goals:

- Run as a normal user on Windows without admin rights.
- Use .NET built-ins wherever possible.
- Require no Node.js, npm, Python, Docker, or global dependency installs.
- Support offline-vendored helper tools and web assets with built-in fallbacks.
- Store config, sessions, approvals, and audit data locally as JSON/JSONL.
- Restrict all file tools to a selected workspace root.
- Default to `Balanced` approval mode: read/search/list and normal workspace text edits run immediately with diff audit; shell/git/destructive/network-sensitive operations require approval.
- Keep `ApprovalFirst`, `ReadOnly`, and `DangerFullAccess` modes available for stricter review or fully trusted local work.
- Redact secrets before sending context to the model.
- Support a minimal session tree so branches are possible without redesign.
- Provide a TUI-first executable that opens a local terminal dashboard by default.
- Produce a self-contained Windows `.exe` in a later phase.

## Non-Goals

These are intentionally postponed:

- Rich localhost web UI
- npm/package ecosystem
- TypeScript-style extension loading
- MCP integration
- sub-agents
- automatic background shell execution outside explicit `DangerFullAccess`
- writes outside the selected workspace root
- cloud-only storage
- provider marketplace
- OAuth subscription providers
- image/document attachments
- compaction and summarization
- HTML export/share
- auto-update

## Exact CLI Commands

Executable name for the MVP: `agent`.

Top-level commands:

| Command | Purpose |
| --- | --- |
| `agent chat --workspace <path> [--approval <mode>] [--mode <mode>]` | Start interactive chat in a workspace |
| `agent chat --workspace <path> --resume <id>` | Resume a session |
| `agent chat --workspace <path> --resume last` | Resume the latest session for a workspace |
| `agent tui [--workspace <path>]` | Open the terminal UI explicitly |
| `agent configure` | Create/update user config, including model and default modes |
| `agent status --workspace <path>` | Show workspace, config, model, and pending approvals |
| `agent sessions --workspace <path>` | List sessions for the workspace |
| `agent version` | Print version |
| `agent help` | Print help |

Interactive slash commands:

| Command | Purpose |
| --- | --- |
| `/help` | Show interactive command help |
| `/status` | Show workspace root, model, session id, pending approvals |
| `/diff` | Show all pending patch proposals |
| `/diff <id>` | Show one pending patch proposal |
| `/approve <id>` | Approve and execute a pending approval request |
| `/reject <id>` | Reject a pending approval request |
| `/sessions` | List sessions for this workspace |
| `/resume <id>` | Switch to a session |
| `/new` | Start a new session |
| `/branch <entryId>` | Set active leaf to an earlier entry and continue from there |
| `/skills` | List discovered skills and prompt templates |
| `/skill <name> [text]` | Inject full skill instructions plus optional user text |
| `/reload` | Reload config, AGENTS.md, skills, and prompts |
| `/quit` | Exit |

## Exact User Flows

### First Run Configuration

1. User runs `agent configure`.
2. CLI asks for model base URL, model id, and API key source.
3. CLI writes user config under `%LOCALAPPDATA%\LocalCodingAgent\config.json`.
4. CLI does not require admin rights or global installation.

### Start Chat

TUI-first flow:

1. User runs `agent`.
2. TUI opens with workspace/config status, sessions, chat, activity, approvals, and diff panes.
3. TUI selects the latest session for the workspace by default, or starts a new one when the user sends the first message.
4. Runtime events are rendered as visible activity rather than hidden logs.

CLI fallback flow:

1. User runs `agent chat --workspace C:\path\repo`.
2. CLI canonicalizes and validates the workspace root.
3. CLI loads config, AGENTS.md, skills, prompts, and recent sessions.
4. CLI creates a new session if none is requested.
5. User types a prompt.
6. Agent streams a response and tool events to the console.

### Read Files

1. Model calls `list_files`, `read_file`, or `search_files`.
2. Tool resolves paths through workspace policy.
3. Tool rejects paths outside workspace.
4. Tool returns bounded output with truncation notices.
5. Tool result is appended to the session.

### Balanced File Edit

1. Model calls `write_file` or `apply_patch` with a workspace-contained text file target.
2. Tool resolves the target through workspace policy.
3. Tool creates a unified diff and an audit/approval record.
4. Tool applies the edit immediately if the request is a normal text edit.
5. Session and audit log record the operation.

### ApprovalFirst Patch

1. Model calls `propose_patch`.
2. Patch service validates target paths and patch shape.
3. Patch service generates unified diff.
4. Approval request is created with status `Pending`.
5. CLI shows the diff and approval id.
6. No file is changed until `/approve <id>`.

### Approve Patch

1. User runs `/approve <id>`.
2. CLI reloads the approval request.
3. Patch service revalidates workspace paths and expected file baselines.
4. Patch is applied only if the request is still valid and approved.
5. Session and audit log record the application.

### Reject Patch

1. User runs `/reject <id>`.
2. Approval request changes to `Rejected`.
3. Session receives a user-visible note.
4. No file is changed.

### Branch Session

1. User runs `/branch <entryId>`.
2. Session active leaf moves to the selected entry.
3. New messages append under that entry.
4. Existing history remains append-only.

## Minimal Tool List

| Tool | Exposed To Model | Approval | Description |
| --- | --- | --- | --- |
| `list_files` | Yes | No | List files under workspace with limits |
| `read_file` | Yes | No | Read bounded line ranges from text files |
| `search_files` | Yes | No | Search text files under workspace |
| `write_file` | Yes | Mode-dependent | Create/replace a normal workspace text file |
| `apply_patch` | Yes | Mode-dependent | Apply a full-content text replacement |
| `propose_patch` | CLI/internal | Creates approval | Propose a file change and produce diff |
| `propose_shell_command` | Yes | Creates approval except in `DangerFullAccess` | Record or execute a command subject to command policy |
| `apply_approved_patch` | No | Requires approved request | Internal user-triggered patch application |

MVP shell policy:

- The model can propose commands.
- `Balanced` and `ApprovalFirst` record command proposals as pending approvals.
- `DangerFullAccess` executes supported shell commands after command policy checks, inside the workspace, with timeout and output limits.
- Dangerous command patterns remain denied even in `DangerFullAccess`.

## Minimal Storage Format

Storage root:

- `%LOCALAPPDATA%\LocalCodingAgent`

Required files/directories:

| Path | Format | Purpose |
| --- | --- | --- |
| `config.json` | JSON | User model and storage defaults |
| `sessions/<workspaceHash>/<sessionId>.jsonl` | JSONL | Session header and append-only entries |
| `approvals/<workspaceHash>/<sessionId>.jsonl` | JSONL | Approval requests and decisions |
| `audit/<yyyy-mm-dd>.jsonl` | JSONL | Sanitized audit events |

Minimal session header fields:

| Field | Required | Meaning |
| --- | --- | --- |
| `type` | Yes | Always `session` |
| `schemaVersion` | Yes | Storage schema version |
| `sessionId` | Yes | Stable session id |
| `workspaceRoot` | Yes | Canonical workspace path |
| `createdAt` | Yes | ISO timestamp |
| `parentSessionId` | No | Source session if forked |

Minimal session entry fields:

| Field | Required | Meaning |
| --- | --- | --- |
| `type` | Yes | `message`, `model_change`, `branch_marker`, or `approval_ref` |
| `entryId` | Yes | Stable entry id |
| `parentEntryId` | No | Parent entry id, null for root |
| `timestamp` | Yes | ISO timestamp |
| `payload` | Yes | Entry-specific JSON payload |

## Minimal Config Format

| Field | Required | Meaning |
| --- | --- | --- |
| `schemaVersion` | Yes | Config schema version |
| `defaultProvider` | Yes | Logical provider name |
| `defaultModel` | Yes | Model/deployment id |
| `providers` | Yes | Provider map |
| `storageRoot` | No | Override storage root |
| `redaction.enabled` | No | Defaults to true |
| `tools.shell.enabled` | No | Defaults to false |
| `defaultExecutionMode` | No | Defaults to `Run` |
| `defaultApprovalMode` | No | Defaults to `Balanced` |
| `toolPaths` | No | Optional configured paths for helper tools such as `rg` and `fd` |

Minimal provider fields:

| Field | Required | Meaning |
| --- | --- | --- |
| `baseUrl` | Yes | OpenAI-compatible base URL |
| `apiKeyEnvironmentVariable` | Yes by default | Environment variable to read |
| `systemRole` | No | Defaults to `system` |
| `supportsTools` | No | Defaults to true |
| `maxOutputTokens` | No | Defaults to conservative value |

## Minimal Approval Flow

Approval statuses:

- `Pending`
- `Approved`
- `Rejected`
- `Applied`
- `Failed`
- `Expired`

Rules:

- `Balanced` writes create a diff/audit record and apply immediately.
- `ApprovalFirst` writes create a pending approval request.
- The request stores operation type, target paths, diff, risk level, created timestamp, and session id.
- Approval must be explicit through `/approve <id>`.
- Rejection must be explicit through `/reject <id>`.
- Applying a patch revalidates workspace boundaries and file baselines.
- Approval ids are single-use.
- Approval events are audited.

## Minimal Model API Integration

MVP model support:

- OpenAI-compatible `/v1/chat/completions`
- Streaming enabled
- Tool/function calls enabled if provider supports them
- API key from environment variable by default
- Custom headers optional
- No provider SDK
- No OAuth

Failure behavior:

- Non-2xx responses become assistant error messages.
- Network errors are displayed and appended to session.
- The user can retry by sending another prompt.

## Minimal Runtime Stop Reasons

The runtime must expose a user-visible stop reason for each turn:

- `completed`
- `waiting_approval`
- `needs_user_input`
- `tool_loop_limit`
- `model_error`
- `cancelled`
- Secrets are redacted from request logs and audit logs.

## Intentionally Postponed

Postpone until after MVP acceptance:

- `Agent.Server`
- `Agent.Frontend`
- local proxy endpoint
- shell execution beyond proposals
- branch summaries
- compaction
- prompt cache/cost accounting
- attachments
- binary/image reads
- rich diff UI
- install script and PATH update
- self-update
- import/export

## Acceptance Criteria

The MVP is accepted when:

- `agent chat --workspace <path>` starts an interactive session.
- The agent can call read-only tools within the workspace.
- Attempts to read outside the workspace are denied and audited.
- The model can call workspace tools; write behavior is controlled by approval mode.
- `Balanced` applies normal workspace text edits with diff audit.
- `ApprovalFirst` creates pending patch approvals.
- `/diff` displays pending patch diffs.
- `/approve <id>` applies an approved patch.
- `/reject <id>` rejects a patch without modifying files.
- Session entries are saved locally and can be resumed.
- Basic branching with `/branch <entryId>` works.
- AGENTS.md instructions are loaded and visible in `/status`.
- Skills metadata is loaded and `/skill <name>` injects skill content.
- Model calls go through an OpenAI-compatible corporate endpoint.
- Secrets are redacted before model context is sent.
- No Node.js, npm, Python, Docker, admin rights, or internet access are required for normal operation after build dependencies are available.
