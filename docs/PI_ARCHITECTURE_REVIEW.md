# Pi Architecture Review

## Scope And Sources

This review treats Pi as an architectural reference, not as a codebase to port. The inspected upstream repository is `earendil-works/pi`, a TypeScript monorepo with package-local documentation under `packages/coding-agent/docs`.

Primary concepts reviewed:

- Agent runtime and event loop from `packages/agent`
- Coding agent CLI/session/tool implementation from `packages/coding-agent`
- Provider abstraction from `packages/ai`
- Terminal UI package from `packages/tui`
- Web component package from `packages/web-ui`
- Public docs for sessions, skills, prompt templates, providers, RPC, settings, and usage

## High-Level Architecture

Pi is a local-first, CLI-oriented coding harness built around a reusable agent runtime. It is intentionally small at the core and makes workflow customization possible through TypeScript extensions, skills, prompt templates, themes, and packages.

The monorepo separates concerns clearly:

| Package | Responsibility |
| --- | --- |
| `pi-agent-core` | Stateful agent runtime, event stream, tool execution, steering/follow-up queues |
| `pi-ai` | Unified multi-provider model API, streaming protocol, model metadata, provider compatibility |
| `pi-coding-agent` | CLI application, sessions, tools, resources, settings, auth, compaction, interactive/print/RPC modes |
| `pi-tui` | Custom terminal UI primitives and differential rendering |
| `pi-web-ui` | Browser chat components, IndexedDB storage, web tools, artifact rendering |

The key architectural idea is that the agent runtime is separate from the interface. The CLI, JSON mode, RPC mode, SDK usage, and web UI can all sit on top of the same evented agent runtime.

## Major Modules And Responsibilities

### Agent Core

The core runtime owns:

- Current agent state: system prompt, model, thinking level, tools, messages, streaming state, pending tool calls
- Prompt execution and continuation
- Streaming assistant message assembly
- Tool call validation and execution
- Lifecycle events for UI and persistence
- Steering and follow-up queues
- Abort handling

Important runtime concepts:

- `AgentMessage` is broader than LLM messages and can include app-specific messages.
- `convertToLlm` filters/transforms runtime messages into provider-compatible messages.
- `transformContext` can prune, compact, or inject context before each LLM call.
- `beforeToolCall` and `afterToolCall` hooks can block or alter tool execution.
- Tool execution may be parallel by default, with per-tool sequential overrides.

### AI Provider Layer

The provider package owns:

- Model metadata and provider registration
- Streaming event protocol
- OpenAI-compatible chat completions support
- OpenAI Responses support
- Anthropic, Google, Azure, Bedrock, Mistral, Groq, OpenRouter, Ollama-style/custom providers, and others
- Provider compatibility flags for nonstandard OpenAI-compatible endpoints
- API key discovery from environment variables and stored auth
- OAuth support for selected subscription providers

For the C# agent, the useful idea is not the provider list. The useful idea is a small provider-neutral model client interface with provider-specific compatibility behavior at the boundary.

### Coding Agent Runtime

The coding-agent package layers product behavior around the generic agent:

- Session creation, persistence, resuming, forking, and tree navigation
- Settings loading and merging
- Auth storage and model resolution
- Built-in tools
- Resource discovery for AGENTS.md, SYSTEM.md, skills, prompts, extensions, and themes
- Slash commands
- Compaction and branch summaries
- Interactive, print/JSON, RPC, and SDK modes

This is the main package to mine for workflows. It is also the package least suitable for direct porting because it is deeply tied to Node, TypeScript, terminal rendering, package installation, and extension loading.

### TUI And Web UI

Pi has a custom TUI package for terminal rendering and a web UI package built with web components and Tailwind. These are useful references for UX ideas, not implementation targets.

The C# product should not port either UI layer. The target environment rules out Node/npm/Tailwind build pipelines, and the first usable product should be CLI-first with an optional static localhost UI later.

## Agent Runtime Flow

Pi's runtime flow is evented:

1. A user prompt is normalized into one or more messages.
2. The agent emits `agent_start` and `turn_start`.
3. User messages emit `message_start` and `message_end`.
4. Before calling the model, runtime messages are transformed and converted into LLM messages.
5. The model response streams as assistant message events.
6. The agent incrementally updates the assistant message and emits `message_update`.
7. The final assistant message emits `message_end`.
8. If the assistant requested tools, tool calls are validated and executed.
9. Tool result messages are appended and emitted.
10. If tool calls occurred and did not terminate the loop, the agent starts another model turn.
11. Steering messages are injected after the current assistant turn and tool batch.
12. Follow-up messages are injected only when the agent would otherwise stop.
13. The agent emits `agent_end`.

Useful C# mapping:

- Keep a domain-level `AgentRuntime` that emits typed events.
- Keep the model boundary narrow.
- Keep message conversion/redaction/context shaping explicit.
- Keep UI and persistence as subscribers to runtime events.

## Tool System Flow

Pi tools are schema-described functions exposed to the model. Each tool has:

- Name, label, description, and parameters
- Optional prompt snippet and tool-specific guidance
- Optional argument preparation for compatibility
- Execution function
- Optional rendering functions for UI
- Optional sequential execution requirement

Built-in coding tools:

- `read`: read files and images with truncation
- `write`: create or overwrite files
- `edit`: exact text replacement with diff rendering
- `bash`: run shell commands with streaming output
- `grep`: search file contents, generally backed by `rg`
- `find`: search file names, generally backed by `fd`
- `ls`: list directories

Important behavior:

- Tool arguments are validated before execution.
- Unknown tools return an error tool result.
- Tool exceptions are converted into error tool results.
- Multiple tools can run concurrently unless one requires sequential execution.
- File mutations to the same real path are serialized.

What should change for C#:

- Do not expose direct write/edit/bash execution to the model.
- Split mutation tools into proposal and approved-apply phases.
- Use .NET built-ins for file listing/search where possible.
- Use approval gates as first-class domain objects, not extension hooks.

## Prompt And Skill Handling

Pi loads project context and resource instructions at startup:

- Global context from `~/.pi/agent/AGENTS.md`
- Project context from `AGENTS.md` or `CLAUDE.md` in parent directories and the current directory
- Optional `.pi/SYSTEM.md` to replace the system prompt
- Optional `.pi/APPEND_SYSTEM.md` to append to the default prompt
- Skills from global, project, package, settings, or CLI locations
- Prompt templates from Markdown files

Skill design is progressive disclosure:

- Only skill name, description, and location are included in the system prompt.
- The model uses the read tool to load the full `SKILL.md` only when needed.
- `/skill:name` can force expansion by embedding the full skill content in the user message.

Prompt templates:

- Markdown files become slash commands.
- Frontmatter provides descriptions and argument hints.
- Arguments can be substituted into template content.

Useful C# mapping:

- Preserve AGENTS.md discovery and ordered merging.
- Preserve progressive skills.
- Preserve simple Markdown prompt templates.
- Avoid TypeScript extensions and npm package resource loading in the MVP.

## Session And Conversation Model

Pi stores sessions as append-only JSONL files. The first line is a session header; subsequent entries form a tree using `id` and `parentId`.

Session entries include:

- Messages
- Model changes
- Thinking level changes
- Compaction summaries
- Branch summaries
- Custom extension entries
- Custom context messages
- Labels
- Session display name changes

The active conversation is built by walking from the active leaf to the root. Branching does not mutate existing history; it moves the leaf and appends new entries under an earlier parent.

Important session concepts to preserve:

- Append-only history
- Branchable conversation tree
- Current leaf pointer
- Session metadata separate from messages
- Local, inspectable JSON storage
- Export/import possible without database dependencies

What to simplify in C# MVP:

- Use JSONL for session events or a single JSON session file, but keep entries append-only.
- Implement branch metadata early enough that storage does not need a breaking redesign later.
- Postpone compaction and HTML export until the core chat/file workflow is stable.

## File Editing Model

Pi's `edit` tool performs exact text replacement:

- The model provides one or more `{ oldText, newText }` replacements.
- Old text must be unique and non-overlapping.
- Matching normalizes line endings and has limited fuzzy matching for whitespace and Unicode punctuation.
- A unified diff is generated for display.
- The file is written immediately if validation succeeds.

Pi's `write` tool creates or overwrites files directly. Parent directories are created automatically.

This is productive but too permissive for the target corporate Windows environment. For the C# agent:

- The model should only propose patches.
- The user must see a diff before any write.
- Applying a patch must require explicit approval.
- Destructive operations must require stronger approval and should be out of MVP scope.

## Approval And Safety Model

Pi intentionally does not ship built-in permission popups or approval gates. It expects users to rely on external isolation, git checkpoints, containers, tmux, or extensions.

Pi has hooks that can implement safety:

- `beforeToolCall` can block a tool.
- `afterToolCall` can modify results.
- Extensions can intercept tool calls and tool results.

For this project, approvals cannot be optional. The target environment requires strict default safety:

- File writes need diff preview and approval.
- Shell commands need explicit approval and should initially be proposal-only.
- Workspace boundaries must be enforced by core services, not by prompt instructions.
- Secret redaction must happen before model context is sent.

## Local Server And Frontend Model

Pi's web UI package is a reusable browser chat UI:

- Web components
- Tailwind CSS
- IndexedDB-backed storage
- Browser-side provider keys/settings/sessions
- Optional proxy behavior for browser environments
- Artifact/tool renderers and sandboxed iframe support

The C# target should preserve only the layering idea:

- CLI remains primary.
- ASP.NET Core Minimal API exposes the same core runtime later.
- Static HTML/CSS/JS is served by the local server.
- Browser storage should not be the source of truth.
- Server-side JSON storage remains canonical.
- Optional local proxy avoids browser CORS/API-key exposure.

## Storage Model

Pi stores local user data under a user config directory:

- `auth.json` for credentials
- `settings.json` for global settings
- project `.pi/settings.json` for project overrides
- `models.json` for custom providers and model overrides
- `sessions/<encoded-cwd>/*.jsonl` for sessions
- resource directories for skills, prompts, themes, extensions

Useful C# mapping:

- Use per-user local application data, not admin/global locations.
- Use JSON or JSONL files, not a database, for MVP.
- Use file locking or atomic replace for writes.
- Keep audit logs separate from sessions.
- Avoid storing raw secrets in sessions, approvals, or audit logs.

## Dependencies And Technology Choices

Pi depends heavily on:

- Node/Bun runtime
- TypeScript
- npm-style packages
- `openai` SDK and multiple provider SDKs
- `typebox` for schemas
- `jiti` for loading TypeScript extensions
- custom TUI implementation
- browser APIs and IndexedDB in web UI
- optional external command-line tools such as `rg` and `fd`

These choices are not appropriate for the new product because the target Windows environment has no Node.js, npm, Python, Docker, admin rights, or reliable internet.

The C# implementation should prefer:

- .NET SDK and Visual Studio Community 2022
- `System.Text.Json`
- `HttpClient`
- `Microsoft.Extensions.*` packages already included with ASP.NET Core templates
- ASP.NET Core Minimal API for optional localhost server
- Static HTML/CSS/JS with no build step
- Self-contained publish for Windows
- User-level install/PATH script

## Conceptually Reusable Ideas

Preserve these:

- Small, evented core runtime
- UI as a subscriber to runtime events
- Tool registry with typed schemas and descriptions
- Distinction between runtime messages and model-visible messages
- Explicit context conversion before model calls
- Session tree and branchable history
- AGENTS.md context loading
- Progressive skills
- Prompt templates
- Provider abstraction and OpenAI-compatible model configuration
- Local-first storage
- Append-only audit mindset

## Concepts Not To Copy

Do not copy these:

- TypeScript extension loading
- npm/git package installation
- Node/Bun runtime assumptions
- Custom TUI renderer internals
- Web UI build pipeline
- Tailwind or bundled web component toolchain
- Browser IndexedDB as canonical storage
- Direct model-triggered file writes
- Direct model-triggered shell execution
- Broad path access with only prompt-level safety
- OAuth subscription provider complexity in MVP
- Auto-downloading helper binaries

## Risks Of Direct Porting

Direct porting would create the wrong product:

- It would reproduce Node-centric abstractions in C# instead of using .NET strengths.
- It would overbuild extension/package mechanics before a safe CLI works.
- It would conflict with corporate restrictions around dependency installation.
- It would preserve unsafe direct mutation flows.
- It would make web UI a parallel product instead of a thin layer over core runtime.
- It would delay the actual MVP: a CLI coding agent with safe file tools, approvals, and OpenAI-compatible API support.

