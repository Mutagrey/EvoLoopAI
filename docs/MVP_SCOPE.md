# MVP Scope

## MVP Goals

The MVP is a CLI-first local coding agent that can safely inspect a selected workspace, talk to an OpenAI-compatible corporate API, propose file changes, and apply those changes only after explicit approval.

Goals:

- Run as a normal user on Windows without admin rights.
- Use .NET built-ins wherever possible.
- Require no Node.js, npm, Python, Docker, or global dependency installs.
- Store config, sessions, approvals, and audit data locally as JSON/JSONL.
- Restrict all file tools to a selected workspace root.
- Redact secrets before sending context to the model.
- Support a minimal session tree so branches are possible without redesign.
- Produce a self-contained Windows `.exe` in a later phase.

## Non-Goals

These are intentionally postponed:

- Localhost web UI
- Rich TUI framework
- npm/package ecosystem
- TypeScript-style extension loading
- MCP integration
- sub-agents
- automatic background shell execution
- direct model-initiated writes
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
| `agent chat --workspace <path>` | Start interactive chat in a workspace |
| `agent chat --workspace <path> --session <id>` | Resume a session |
| `agent configure` | Create/update user config |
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

### Propose Patch

1. Model calls `propose_patch`.
2. Patch service validates target paths and patch shape.
3. Patch service generates unified diff.
4. Approval request is created with status `Pending`.
5. CLI shows the diff and approval id.
6. No file is changed.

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
| `propose_patch` | Yes | Creates approval | Propose a file change and produce diff |
| `propose_shell_command` | Yes | Creates approval | Record command proposal; execution can be disabled |
| `apply_approved_patch` | No | Requires approved request | Internal user-triggered patch application |

MVP shell policy:

- The model can propose commands.
- The CLI records command proposals.
- Actual shell execution may be completely disabled in MVP.
- If implemented, execution must require `/approve <id>`.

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

- Each proposed write creates an approval request.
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
- The model can propose a patch but cannot directly write files.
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

