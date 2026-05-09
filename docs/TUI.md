# TUI Usage

The primary executable is `agent`. Running it with no arguments opens the terminal UI.

```sh
agent
```

For development from source:

```sh
dotnet run --project src/Agent.Tui
dotnet run --project src/Agent.Tui -- tui --workspace .
```

## First Run

1. Open the TUI with `agent`.
2. Use `Settings` or run `agent configure --api-base-url <url> --api-key-env <name> --model <model>`.
3. Set the API key in the named environment variable. The key is not stored in config.
4. Select or enter a workspace path.
5. Type a message in the chat input.

## Layout

- Left panel: sessions for the selected workspace.
- Center panel: chat transcript and message input.
- Right panel: runtime activity, pending approvals, and selected diff or shell command.
- Status bar: common shortcuts such as refresh, settings, and quit.

## Runtime Visibility

The TUI shows observable agent work:

- turn start and stop;
- tool loop iteration counts;
- tool requests and sanitized arguments;
- tool results and failures;
- pending approval ids;
- stop reasons such as `completed`, `waiting_approval`, `tool_loop_limit`, `model_error`, and `cancelled`.

The TUI does not display hidden model chain-of-thought. If the model writes a plan or summary as normal assistant text, it appears in the transcript.

## CLI Fallback

The same executable dispatches command-line operations when arguments are provided:

```sh
agent --help
agent status
agent chat --workspace .
agent chat --workspace . --resume last
agent sessions --workspace .
agent diff --workspace .
agent approve <id> --workspace .
agent reject <id> --workspace .
agent server --workspace . --listen http://127.0.0.1:5057
```

The standalone fallback CLI project builds as `agent-cli` for diagnostics and scripts that explicitly want the non-TUI target.
