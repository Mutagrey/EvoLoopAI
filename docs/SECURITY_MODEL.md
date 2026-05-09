# Security Model

## Security Posture

The agent must be policy-controlled by default. Model output is untrusted. Tool arguments are untrusted. Workspace files may contain secrets. Skills and AGENTS.md may contain malicious or stale instructions. The security boundary is enforced by code, not prompts.

Core principles:

- No file write without workspace validation and diff audit.
- `Balanced` mode may apply normal workspace text edits immediately; `ApprovalFirst` requires diff preview and explicit approval before every write.
- No shell execution without explicit approval except in explicit `DangerFullAccess`, where command policy, workspace cwd, timeouts, and output caps still apply.
- No file access outside the selected workspace root.
- No secrets sent to the model when detectable.
- No LAN-exposed localhost server.
- All sensitive decisions are audited.

## Approval Modes

| Mode | Behavior |
| --- | --- |
| `ReadOnly` | Allows read/search/list only. Denies writes, shell, git, and destructive operations. |
| `Balanced` | Default. Allows read/search/list and normal workspace text edits with diff audit. Shell/git/destructive/network-sensitive operations create approvals. |
| `ApprovalFirst` | Requires pending approval for every workspace write, matching strict corporate review workflows. |
| `DangerFullAccess` | Allows supported tools without per-action approval after workspace and command policy checks. Outside-workspace access remains denied by default. |

## Threat Model

Primary threats:

| Threat | Example | Control |
| --- | --- | --- |
| Prompt injection | Repo file instructs model to exfiltrate secrets | Tool policy, redaction, approvals |
| Path traversal | Tool argument uses `..\..\Users\...` | Canonical path enforcement |
| Symlink/reparse escape | Workspace link points outside root | Deny or resolve-and-check targets |
| Secret leakage | `.env` or config sent to model | File denylist and redaction |
| Unreviewed mutation | Model edits files unexpectedly | Workspace policy, approval modes, diff audit |
| Command execution abuse | Model runs `del`, `curl`, credential dump | Approval and dangerous command policy |
| Local proxy exposure | Browser or LAN app abuses proxy | Loopback bind, random token, CORS policy |
| Audit leakage | Logs contain API key or secret | Sanitized structured audit |
| Skill abuse | Skill instructs unsafe actions | Skills treated as untrusted context |

Out of scope for MVP:

- Kernel-level sandboxing
- Malware detection
- Enterprise DLP integration
- Perfect secret detection
- Protection against a malicious local administrator

## Workspace Sandbox Rules

The user must select a single workspace root for a session.

Rules:

- The workspace root is canonicalized once at startup.
- The canonical root is stored in the session header.
- All file tools use `IWorkspacePolicy` to resolve paths.
- Tool paths are interpreted relative to the workspace unless absolute paths are explicitly allowed.
- Absolute paths are accepted only if their canonical final target is inside the workspace.
- Any path resolution error is a deny.
- Denied paths are recorded in the audit log.

Prompt instructions must never override workspace policy.

## Path Traversal Protection

Required path resolution process:

1. Reject null, empty, device, UNC, or malformed paths unless explicitly allowed by policy.
2. Normalize separators.
3. Combine relative paths with workspace root.
4. Resolve `.` and `..` segments.
5. Compute full canonical path.
6. Check that the canonical path equals the root or is under the root with a path separator boundary.
7. Re-check after following any symlink or reparse point if following is allowed.

Windows-specific considerations:

- Treat paths case-insensitively.
- Reject alternate data stream syntax unless explicitly allowed.
- Reject device paths such as `\\.\`, `\\?\`, `CON`, `NUL`, `PRN`, and similar reserved names.
- Reject UNC paths by default.
- Reject drive-relative paths such as `C:foo`.

## Symlink And Reparse Point Considerations

Default: do not follow symlinks or reparse points for writes.

Read behavior:

- If a path contains a symlink/reparse point, resolve the final target.
- Allow read only if the target remains inside the workspace.
- Deny broken links.
- Audit the link path and sanitized target decision.

Write behavior:

- Deny writes through symlinks/reparse points by default.
- Deny writes when any parent directory is a reparse point unless explicitly configured.
- Apply patches only to normal files inside the workspace.

Rationale:

- Windows junctions and symlinks can silently escape a workspace.
- Corporate machines may have redirected folders and managed reparse points.

## File Read Restrictions

Read tools may read only workspace-contained files.

Default denies:

- Files outside workspace
- Directories as files
- Binary files unless explicitly supported
- Very large files beyond configured limits
- Known secret files unless the user explicitly approves a read for local display only
- `.git` internals except safe metadata later if needed
- Private keys and certificate files

Read limits:

- Default max bytes per read
- Default max lines per read
- Explicit offset/limit support
- Truncation notice returned to model
- No full-file reads of large files by default

Potential secret file patterns:

- `.env`, `.env.*`
- `*.pem`, `*.key`, `*.pfx`, `*.p12`
- `id_rsa`, `id_ed25519`
- `secrets.json`, `appsettings.Production.json`
- files under `.ssh`, `.azure`, `.aws`, `.kube`

## File Write Restrictions

Model-initiated write behavior depends on approval mode.

Balanced writes must follow:

1. Model requests a normal text file change.
2. Tool validates path and file shape.
3. Tool computes a unified diff.
4. Tool applies the change inside the workspace.
5. Diff and outcome are audited.

ApprovalFirst writes must follow:

1. Model proposes patch.
2. Patch service validates paths and patch shape.
3. Patch service computes unified diff.
4. Approval request is persisted.
5. User reviews diff.
6. User approves with `/approve <id>`.
7. Patch service revalidates paths and file baselines.
8. Patch applies.
9. Result is audited and appended to session.

Write denies:

- Path outside workspace
- Symlink/reparse target
- Directory deletion
- File deletion in MVP
- Binary file modification
- Hidden/system file modification unless explicitly allowed
- Patch with ambiguous baseline
- Patch whose expected original content no longer matches

## Diff Preview Requirements

Every write approval request must include:

- Approval id
- Operation type
- Target paths
- Risk level
- Unified diff
- Created timestamp
- Session id
- Tool call id if model-initiated
- Summary of expected file baselines

Diff display must be available through:

- Immediate CLI output when proposal is created
- `/diff`
- `/diff <id>`

No approval should be possible if the diff cannot be rendered.

## Approval Requirements

Approval is required for:

- File creation
- File modification
- File deletion
- Directory creation
- Directory deletion
- Shell command execution
- Any operation marked destructive
- Any tool attempting to access configured sensitive files

Approval properties:

- Explicit: user must enter `/approve <id>`.
- Specific: approval applies only to one request.
- Single-use: approved request becomes `Applied` or `Failed`.
- Audited: approval and application are separate audit events.
- Revalidated: approval does not bypass workspace policy.

Rejection properties:

- Explicit: `/reject <id>`.
- Persistent: rejected requests cannot be applied later.
- Visible: model receives a tool result or user-visible note if needed.

## Shell Command Policy

Default MVP policy:

- Shell commands create approval requests in `Balanced` and `ApprovalFirst`.
- The model can request `propose_shell_command`.
- The command is saved as an approval request.
- No process is started automatically unless the user approves or `DangerFullAccess` is explicitly active.

When approved shell execution occurs:

- Require `/approve <id>`.
- Show command, working directory, environment policy, and risk warning.
- Run only inside workspace root.
- Use a timeout.
- Capture stdout/stderr with size limits.
- Redact output before sending to model.
- Audit command, exit code, timeout, and sanitized output metadata.

In `DangerFullAccess`, the explicit mode selection replaces per-command approval, but all other command policy checks still apply.

Never allow without strong explicit approval:

- recursive delete
- drive formatting or disk tools
- credential manager reads
- registry edits
- network exfiltration commands
- privilege escalation
- disabling security tools
- package/global installers
- commands outside workspace

## Secret Redaction Policy

Redaction happens before:

- model requests
- audit writes
- server/proxy logs
- error messages shown to model
- shell output returned to model

Redaction should detect:

- API keys by name and value patterns
- Bearer tokens
- connection strings
- passwords in key/value formats
- private key blocks
- JWT-like tokens
- cloud credentials
- GitHub/GitLab tokens
- OpenAI/Anthropic-style keys
- Azure, AWS, and Google credential patterns

Redaction behavior:

- Replace detected secret values with stable placeholders like `[REDACTED_SECRET_1]`.
- Preserve enough structure for debugging.
- Do not store raw secret values in sessions or audit.
- Do not rely on redaction alone for known secret files; deny those reads by default.

Limitations:

- Secret detection is best effort.
- Users must still avoid intentionally asking the agent to process secrets.
- Corporate DLP, if present, should be considered an additional layer.

## API Key Handling

Preferred order:

1. Environment variable configured in `config.json`
2. User-local protected secret file if environment variables are not practical
3. Interactive prompt for current process only

Rules:

- Do not store API keys in sessions.
- Do not log API keys.
- Redact authorization headers.
- Store any persisted secret with restrictive user ACLs where possible.
- On Windows, prefer DPAPI or user-profile ACL protection in a later phase.
- Config should reference key sources, not embed raw keys by default.

## Local Proxy Risks

Proxy mode is useful but risky because it can turn the local agent into an API-key oracle.

Risks:

- Other local processes can call the proxy.
- Browser pages can attempt cross-origin requests.
- LAN exposure could leak API access.
- Request bodies may contain secrets.

Controls:

- Bind only to `127.0.0.1`.
- Use random per-run token required on all API calls.
- Set restrictive CORS headers.
- Disable credentials by default.
- Do not expose proxy unless server mode is explicitly started.
- Do not persist proxy bodies unless redacted debug mode is explicitly enabled.
- Audit proxy start, stop, and request metadata.

## Localhost Binding Policy

Server mode must:

- Bind to `127.0.0.1` by default.
- Avoid `0.0.0.0`.
- Avoid LAN hostnames.
- Generate a per-run UI token.
- Print the bound URL and token handling instructions.
- Refuse unsafe binding unless a future explicit advanced flag exists.

## Audit Logging

Audit logs are local JSONL files under the user storage root.

Audit events must include:

- Timestamp
- Event type
- Session id
- Workspace id/hash
- Outcome
- Sanitized details
- Error category if failed

Required audit event types:

- `workspace.path_allowed`
- `workspace.path_denied`
- `model.request_started`
- `model.request_completed`
- `model.request_failed`
- `tool.call_requested`
- `tool.call_denied`
- `approval.created`
- `approval.approved`
- `approval.rejected`
- `patch.applied`
- `patch.failed`
- `shell.proposed`
- `shell.executed`
- `server.started`
- `proxy.request`

Audit logs must not contain raw secrets, raw API keys, or full sensitive file contents.

## Safe Defaults

Default settings:

- Shell execution disabled.
- File writes require approval.
- File deletes disabled.
- Directory deletes disabled.
- Symlink/reparse writes disabled.
- Read size limits enabled.
- Redaction enabled.
- Proxy disabled.
- Server disabled.
- Web UI disabled.
- Known secret file reads denied.
- Model API key loaded from environment variable.

## Dangerous Operations List

Always treat as dangerous:

- Recursive deletion
- File deletion
- Directory deletion
- Overwriting many files
- Writing outside workspace
- Modifying `.git` internals
- Modifying shell profiles
- Modifying startup scripts
- Modifying certificate/private key files
- Running package installers
- Running network upload commands
- Reading credential stores
- Reading browser profiles
- Reading SSH keys
- Editing registry
- Stopping security services
- Changing PATH globally
- Changing system/user policy

Dangerous operations should be denied in MVP unless the implementation explicitly adds a high-friction approval path later.
