# AGENTS.md

Guidance for coding agents working in this repository.

## Product Direction

- This project is a local-first C#/.NET coding agent for restricted corporate Windows environments.
- Development may happen on macOS or Linux, so code should remain cross-platform unless a phase explicitly targets Windows packaging or installation.
- The first usable product is the CLI. The web UI and localhost server are later layers over the same core runtime.
- Follow the architecture documents in `docs/` before adding new project areas.
- Implement phases sequentially from `docs/IMPLEMENTATION_PLAN.md`; do not jump ahead without explicit user approval.

## Architecture Boundaries

- Keep the solution structure simple: `Agent.Core`, `Agent.Storage`, `Agent.Tools`, `Agent.Cli`, and tests until a later phase explicitly adds server/frontend projects.
- Do not add ASP.NET, web UI, frontend assets, model calls, tools, patching, or approval application before their planned phases.
- Prefer .NET built-ins. Do not add external packages unless there is a clear, documented reason.
- Do not introduce framework-style abstractions before there is a real use case.
- Do not duplicate concepts across projects. Put domain contracts in `Agent.Core`, persistence in `Agent.Storage`, CLI rendering in `Agent.Cli`, and tool implementations in `Agent.Tools`.

## Code Style

- Write the smallest correct code that keeps the next phase possible.
- Avoid speculative interfaces, factories, managers, registries, and inheritance hierarchies.
- Prefer plain records/classes and explicit methods over generic infrastructure.
- Keep placeholders honest: they should make phase boundaries clear, not simulate unfinished features.
- Avoid code duplication. If two paths share behavior, extract a small helper only when the duplication is real.
- Keep comments rare and useful. Explain constraints or non-obvious safety decisions, not obvious statements.

## Security And Safety

- Workspace access must remain constrained to a selected workspace root.
- No file write workflow should bypass diff preview and approval once write tools exist.
- No shell execution should occur without explicit approval unless the user explicitly selected `DangerFullAccess`; command policy, workspace cwd, timeouts, output caps, and audit still apply.
- Do not store secrets in source files, docs, sample config, sessions, audit logs, or test fixtures.
- Redaction and auditability are architectural requirements, not optional polish.

## Token And Context Discipline

- Read only the files needed for the current phase or question.
- Prefer targeted `rg`, `find`, and short file slices over bulk-loading large files.
- Summarize already-known docs instead of rereading them repeatedly.
- Keep progress updates short and factual.
- Do not generate large code blocks, templates, or scaffolds unless they are required for the current phase.

## Build And Test Discipline

- Do not run long builds or broad test suites repeatedly.
- Before running a build or test, decide what it is meant to validate.
- Prefer one focused validation pass after a coherent set of edits.
- If a build hangs or appears blocked by the local environment, stop relying on it and report that clearly instead of retrying indefinitely.
- Treat macOS build quirks as local development issues unless they also affect the Windows target or cross-platform runtime behavior.
- Do not add package restores, network-dependent commands, Docker steps, npm commands, Python scripts, or global installs.

## Change Discipline

- Create only files needed by the requested phase.
- Do not modify unrelated documentation or source files.
- Do not reformat files unrelated to the task.
- Do not delete or revert user changes unless explicitly requested.
- Keep README and docs aligned with the current implemented phase, not future aspirations.
