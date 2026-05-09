using Agent.Cli;
using Agent.Core.Approvals;
using Agent.Core.Configuration;
using Agent.Core.Context;
using Agent.Core.Models;
using Agent.Core.Runtime;
using Agent.Core.Sessions;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Storage.Configuration;
using Agent.Storage.Resources;
using Agent.Storage.Sessions;
using Agent.Tools;
using Agent.Tools.Approvals;
using System.Text.Json;
using Terminal.Gui;

if (args.Length > 0 && !string.Equals(args[0], "tui", StringComparison.OrdinalIgnoreCase))
{
    if (string.Equals(args[0], "server", StringComparison.OrdinalIgnoreCase))
    {
        return await AgentServerProgram.RunAsync(args.Skip(1).ToArray());
    }

    return await CliProgram.RunAsync(args, Console.In, Console.Out, Console.Error);
}

return await TuiProgram.RunAsync(args.Skip(args.Length > 0 ? 1 : 0).ToArray());

internal sealed class TuiProgram
{
    private readonly AppDataPaths _paths;
    private readonly JsonConfigurationStore _configurationStore = new();
    private ConfigurationLoadResult _configurationResult;
    private WorkspaceContext _workspace;
    private readonly JsonlSessionStore _sessionStore;
    private readonly ApprovalStore _approvalStore;
    private readonly AuditLog _auditLog;
    private AgentContextBundle _context;
    private string? _sessionId;
    private string? _activeParentEntryId;
    private readonly List<ChatMessage> _history = new();
    private readonly List<SessionRecord> _sessions = new();
    private readonly List<ApprovalRequest> _approvals = new();
    private readonly List<string> _sessionRows = new();
    private readonly List<string> _approvalRows = new();

    private Window _window = null!;
    private TextField _workspaceField = null!;
    private Label _configLabel = null!;
    private Label _modeLabel = null!;
    private ListView _sessionsList = null!;
    private ListView _approvalsList = null!;
    private TextView _transcript = null!;
    private TextView _activity = null!;
    private TextView _diff = null!;
    private TextField _message = null!;
    private Button _sendButton = null!;

    private TuiProgram(string? workspacePath)
    {
        _paths = AppDataDirectory.Resolve();
        AppStorageInitializer.EnsureCreated(_paths);
        _configurationResult = _configurationStore.Load(_paths);
        _workspace = WorkspaceSelector.Select(workspacePath);
        _sessionStore = new JsonlSessionStore(_paths);
        _approvalStore = new ApprovalStore(_paths);
        _auditLog = new AuditLog(_paths);
        _context = new ResourceLoader().Load(_paths, _workspace);
    }

    public static Task<int> RunAsync(string[] args)
    {
        var workspacePath = ReadOption(args, "--workspace") ?? ReadOption(args, "-w");
        return new TuiProgram(workspacePath).RunAsync();
    }

    private Task<int> RunAsync()
    {
        Application.Init();
        try
        {
            BuildUi();
            LoadWorkspace(_workspace.RootPath);
            Application.Run();
            return Task.FromResult(0);
        }
        finally
        {
            Application.Shutdown();
        }
    }

    private void BuildUi()
    {
        var top = Application.Top;
        var menu = new MenuBar(new[]
        {
            new MenuBarItem("_Agent", new[]
            {
                new MenuItem("_Settings", "", ShowSettings),
                new MenuItem("_Quit", "", () => Application.RequestStop())
            }),
            new MenuBarItem("_Session", new[]
            {
                new MenuItem("_New", "", NewSession),
                new MenuItem("_Reload", "", RefreshAll)
            })
        });
        top.Add(menu);

        _window = new Window("EvoLoop Local Coding Agent")
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill()
        };
        top.Add(_window);

        var workspaceLabel = new Label("Workspace")
        {
            X = 1,
            Y = 0
        };
        _workspaceField = new TextField("")
        {
            X = Pos.Right(workspaceLabel) + 1,
            Y = 0,
            Width = Dim.Fill(32)
        };
        var openButton = new Button("Open")
        {
            X = Pos.Right(_workspaceField) + 1,
            Y = 0
        };
        openButton.Clicked += () => LoadWorkspace(_workspaceField.Text.ToString() ?? ".");
        var settingsButton = new Button("Settings")
        {
            X = Pos.Right(openButton) + 1,
            Y = 0
        };
        settingsButton.Clicked += ShowSettings;

        _configLabel = new Label("")
        {
            X = 1,
            Y = 1,
            Width = Dim.Percent(70)
        };
        _modeLabel = new Label("")
        {
            X = Pos.Right(_configLabel) + 1,
            Y = 1,
            Width = Dim.Fill()
        };

        var left = new FrameView("Sessions")
        {
            X = 0,
            Y = 3,
            Width = 30,
            Height = Dim.Fill(7)
        };
        _sessionsList = new ListView(_sessionRows)
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(3)
        };
        var loadSession = new Button("Load")
        {
            X = 0,
            Y = Pos.Bottom(_sessionsList)
        };
        loadSession.Clicked += LoadSelectedSession;
        var newSession = new Button("New")
        {
            X = Pos.Right(loadSession) + 1,
            Y = Pos.Top(loadSession)
        };
        newSession.Clicked += NewSession;
        left.Add(_sessionsList, loadSession, newSession);

        var center = new FrameView("Chat")
        {
            X = Pos.Right(left),
            Y = 3,
            Width = Dim.Fill(44),
            Height = Dim.Fill(7)
        };
        _transcript = new TextView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(4),
            ReadOnly = true,
            WordWrap = true
        };
        _message = new TextField("")
        {
            X = 0,
            Y = Pos.Bottom(_transcript),
            Width = Dim.Fill(10)
        };
        _sendButton = new Button("Send")
        {
            X = Pos.Right(_message) + 1,
            Y = Pos.Top(_message)
        };
        _sendButton.Clicked += async () => await SendMessageAsync();
        center.Add(_transcript, _message, _sendButton);

        var right = new FrameView("Activity / Approvals")
        {
            X = Pos.Right(center),
            Y = 3,
            Width = 44,
            Height = Dim.Fill(7)
        };
        _activity = new TextView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = 8,
            ReadOnly = true,
            WordWrap = true
        };
        _approvalsList = new ListView(_approvalRows)
        {
            X = 0,
            Y = Pos.Bottom(_activity),
            Width = Dim.Fill(),
            Height = 5
        };
        var showDiff = new Button("Diff")
        {
            X = 0,
            Y = Pos.Bottom(_approvalsList)
        };
        showDiff.Clicked += ShowSelectedApproval;
        var approve = new Button("Approve")
        {
            X = Pos.Right(showDiff) + 1,
            Y = Pos.Top(showDiff)
        };
        approve.Clicked += () => DecideSelectedApproval(approve: true);
        var reject = new Button("Reject")
        {
            X = Pos.Right(approve) + 1,
            Y = Pos.Top(approve)
        };
        reject.Clicked += () => DecideSelectedApproval(approve: false);
        _diff = new TextView
        {
            X = 0,
            Y = Pos.Bottom(showDiff),
            Width = Dim.Fill(),
            Height = Dim.Fill(),
            ReadOnly = true,
            WordWrap = false
        };
        right.Add(_activity, _approvalsList, showDiff, approve, reject, _diff);

        var status = new StatusBar(new[]
        {
            new StatusItem(Key.CtrlMask | Key.Q, "~^Q~ Quit", () => Application.RequestStop()),
            new StatusItem(Key.F2, "~F2~ Settings", ShowSettings),
            new StatusItem(Key.F5, "~F5~ Refresh", RefreshAll)
        });

        _window.Add(workspaceLabel, _workspaceField, openButton, settingsButton, _configLabel, _modeLabel, left, center, right);
        top.Add(status);
    }

    private void LoadWorkspace(string path)
    {
        var selected = WorkspaceSelector.Select(string.IsNullOrWhiteSpace(path) ? "." : path);
        if (!selected.Exists)
        {
            ShowError(selected.Warning ?? "Workspace does not exist.");
            return;
        }

        _workspace = selected;
        _workspaceField.Text = _workspace.RootPath;
        _configurationResult = _configurationStore.Load(_paths);
        _context = new ResourceLoader().Load(_paths, _workspace);
        RememberWorkspace(_workspace.RootPath);
        AddSystemPrompt();
        SelectLatestSession();
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshHeader();
        RefreshSessions();
        RefreshApprovals();
        LoadTranscript();
    }

    private void RefreshHeader()
    {
        var config = _configurationResult.Configuration;
        var model = string.IsNullOrWhiteSpace(config.DefaultModel) ? "(model not set)" : config.DefaultModel;
        var configState = _configurationResult.Exists ? "config ok" : "config missing";
        _configLabel.Text = $"{configState}; {model}";
        _modeLabel.Text = $"mode {config.DefaultExecutionMode}; approval {config.DefaultApprovalMode}";
    }

    private void RefreshSessions()
    {
        _sessions.Clear();
        _sessions.AddRange(_sessionStore.ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, _workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc));

        _sessionRows.Clear();
        _sessionRows.AddRange(_sessions.Select(session =>
            $"{ShortId(session.Id)}  {session.CreatedAtUtc:yyyy-MM-dd HH:mm}  {session.Title ?? "(untitled)"}"));

        _sessionsList.SetSource(_sessionRows);
    }

    private void RefreshApprovals()
    {
        _approvals.Clear();
        _approvals.AddRange(_approvalStore.ListPending(_workspace.RootPath)
            .OrderByDescending(approval => approval.CreatedAtUtc));

        _approvalRows.Clear();
        _approvalRows.AddRange(_approvals.Select(approval =>
            $"{ShortId(approval.Id)}  {approval.OperationType}  {string.Join(", ", approval.TargetPaths)}"));

        _approvalsList.SetSource(_approvalRows);
        _diff.Text = _approvals.Count == 0 ? "" : _approvals[0].Diff;
    }

    private void SelectLatestSession()
    {
        var latest = _sessionStore.ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, _workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc)
            .FirstOrDefault();

        _sessionId = latest?.Id;
        RestoreHistory();
    }

    private void LoadSelectedSession()
    {
        if (_sessions.Count == 0 || _sessionsList.SelectedItem < 0 || _sessionsList.SelectedItem >= _sessions.Count)
        {
            return;
        }

        _sessionId = _sessions[_sessionsList.SelectedItem].Id;
        RestoreHistory();
        LoadTranscript();
        AddActivity($"Loaded session {_sessionId}");
    }

    private void NewSession()
    {
        _history.Clear();
        AddSystemPrompt();
        _sessionId = NewSessionId();
        _activeParentEntryId = null;
        _sessionStore.AppendSession(new SessionRecord(
            _sessionId,
            ParentSessionId: null,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            WorkspaceRoot: _workspace.RootPath,
            Title: null));
        _transcript.Text = "";
        AddActivity($"Started session {_sessionId}");
        RefreshSessions();
    }

    private void RestoreHistory()
    {
        _history.Clear();
        AddSystemPrompt();
        _activeParentEntryId = null;

        if (string.IsNullOrWhiteSpace(_sessionId))
        {
            return;
        }

        var entries = _sessionStore.ReadEntries(_sessionId);
        var tree = new SessionTree(entries);
        _activeParentEntryId = tree.FindLatestLeaf();
        _history.AddRange(tree.ToMessages(_activeParentEntryId));
    }

    private void LoadTranscript()
    {
        if (string.IsNullOrWhiteSpace(_sessionId))
        {
            _transcript.Text = "No session selected. Type a message to start one.";
            return;
        }

        var events = _sessionStore.ReadEvents(_sessionId)
            .Where(sessionEvent => sessionEvent.Kind == "message")
            .Select(TryReadMessage)
            .Where(message => message is not null)
            .Select(message => $"{message!.Value.Role}: {message.Value.Content}")
            .ToArray();

        _transcript.Text = events.Length == 0
            ? "No messages yet."
            : string.Join(Environment.NewLine + Environment.NewLine, events);
    }

    private async Task SendMessageAsync()
    {
        var text = _message.Text.ToString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (!_workspace.Exists)
        {
            ShowError("Workspace does not exist.");
            return;
        }

        var config = _configurationResult.Configuration;
        if (string.IsNullOrWhiteSpace(config.DefaultModel))
        {
            ShowError("Default model is not configured. Open Settings or run configure first.");
            return;
        }

        EnsureSession();
        _message.Text = "";
        _sendButton.Enabled = false;
        AppendTranscript("user", text);
        AppendMessageEvent(_sessionId!, "user", text);
        var userEntryId = AppendEntry(_sessionId!, _activeParentEntryId, "user", text);

        var runtime = new AgentRuntime(
            new OpenAiChatCompletionsClient(new HttpClient(), config),
            config.DefaultModel,
            CreateToolExecutor(_sessionId),
            AgentRuntimeOptions.ForMode(config.DefaultExecutionMode));

        var assistantText = "";

        try
        {
            await foreach (var runtimeEvent in runtime.RunTurnAsync(_history, text, CancellationToken.None))
            {
                switch (runtimeEvent)
                {
                    case AgentTurnStarted started:
                        AddActivity($"turn started; max tool turns {started.MaxToolTurns}");
                        AppendRuntimeEvent(_sessionId!, "turn_started", new { started.MaxToolTurns });
                        break;

                    case AgentToolLoopIteration iteration:
                        AddActivity($"loop {iteration.TurnIndex}/{iteration.MaxToolTurns}");
                        AppendRuntimeEvent(_sessionId!, "tool_loop_iteration", new { iteration.TurnIndex, iteration.MaxToolTurns });
                        break;

                    case AgentAssistantTextDelta delta:
                        assistantText += delta.Text;
                        break;

                    case AgentToolCallObserved observed:
                        AddActivity($"tool requested: {observed.Name ?? "unknown"}");
                        AppendRuntimeEvent(_sessionId!, "tool_call_observed", new
                        {
                            observed.Index,
                            observed.Id,
                            observed.Name,
                            observed.ArgumentsDelta
                        });
                        break;

                    case AgentToolCallStarted started:
                        AddActivity($"running {started.Name} {SanitizeArguments(started.ArgumentsJson)}");
                        AppendRuntimeEvent(_sessionId!, "tool_call_started", new
                        {
                            started.Id,
                            started.Name,
                            started.ArgumentsJson
                        });
                        break;

                    case AgentToolCallCompleted completed:
                        AddActivity($"{completed.Name} success={completed.Success}");
                        AppendRuntimeEvent(_sessionId!, "tool_result", new
                        {
                            completed.Id,
                            completed.Name,
                            completed.Success,
                            completed.Content
                        });
                        break;

                    case AgentApprovalCreated approval:
                        AddActivity($"waiting approval: {approval.ApprovalId}");
                        AppendRuntimeEvent(_sessionId!, "approval_created", new
                        {
                            approval.ApprovalId,
                            approval.OperationType
                        });
                        RefreshApprovals();
                        break;

                    case AgentTurnCompleted completed:
                        assistantText = string.IsNullOrEmpty(completed.AssistantMessage)
                            ? assistantText
                            : completed.AssistantMessage;
                        if (!string.IsNullOrWhiteSpace(assistantText))
                        {
                            AppendTranscript("assistant", assistantText);
                            _history.Add(new ChatMessage("user", text));
                            _history.Add(new ChatMessage("assistant", assistantText));
                            AppendMessageEvent(_sessionId!, "assistant", assistantText);
                            _activeParentEntryId = AppendEntry(_sessionId!, userEntryId, "assistant", assistantText);
                        }
                        else
                        {
                            AppendTranscript("assistant", $"[{completed.StopReason}]");
                        }
                        AppendRuntimeEvent(_sessionId!, "turn_completed", new { completed.StopReason });
                        AddActivity($"turn stopped: {completed.StopReason}");
                        break;

                    case AgentRuntimeError error:
                        AddActivity($"model error: {error.Message}");
                        AppendRuntimeEvent(_sessionId!, "model_error", new
                        {
                            error.Message,
                            error.StatusCode
                        });
                        break;
                }
            }
        }
        finally
        {
            _sendButton.Enabled = true;
            RefreshSessions();
            RefreshApprovals();
        }
    }

    private void EnsureSession()
    {
        if (!string.IsNullOrWhiteSpace(_sessionId))
        {
            return;
        }

        NewSession();
    }

    private void ShowSelectedApproval()
    {
        if (_approvals.Count == 0 || _approvalsList.SelectedItem < 0 || _approvalsList.SelectedItem >= _approvals.Count)
        {
            return;
        }

        var approval = _approvals[_approvalsList.SelectedItem];
        _diff.Text = approval.OperationType == "shell"
            ? $"Command: {approval.Command}{Environment.NewLine}Working directory: {approval.WorkingDirectory}{Environment.NewLine}Timeout: {approval.TimeoutSeconds}"
            : approval.Diff;
    }

    private void DecideSelectedApproval(bool approve)
    {
        if (_approvals.Count == 0 || _approvalsList.SelectedItem < 0 || _approvalsList.SelectedItem >= _approvals.Count)
        {
            return;
        }

        var approval = _approvals[_approvalsList.SelectedItem];
        var workflow = new ApprovalWorkflow(_approvalStore, _auditLog);
        var result = approve
            ? workflow.ApprovePatch(_workspace, approval.Id)
            : workflow.Reject(_workspace, approval.Id);

        AddActivity(result.Message);
        RefreshApprovals();
    }

    private void ShowSettings()
    {
        var config = _configurationResult.Configuration;
        var dialog = new Dialog("Settings", 76, 20);
        var baseUrl = new TextField(config.ApiBaseUrl ?? "")
        {
            X = 20,
            Y = 1,
            Width = 50
        };
        var apiKeyEnv = new TextField(config.ApiKeyEnvironmentVariable ?? "")
        {
            X = 20,
            Y = 3,
            Width = 50
        };
        var model = new TextField(config.DefaultModel ?? "")
        {
            X = 20,
            Y = 5,
            Width = 50
        };
        var mode = new TextField(config.DefaultExecutionMode.ToString())
        {
            X = 20,
            Y = 7,
            Width = 20
        };
        var approval = new TextField(config.DefaultApprovalMode.ToString())
        {
            X = 20,
            Y = 9,
            Width = 20
        };
        var warning = new Label(_configurationResult.Warning ?? "")
        {
            X = 1,
            Y = 11,
            Width = 70,
            Height = 2
        };
        dialog.Add(
            new Label("API base URL") { X = 1, Y = 1 },
            baseUrl,
            new Label("API key env var") { X = 1, Y = 3 },
            apiKeyEnv,
            new Label("Model") { X = 1, Y = 5 },
            model,
            new Label("Mode") { X = 1, Y = 7 },
            mode,
            new Label("Approval") { X = 1, Y = 9 },
            approval,
            warning);
        var save = new Button("Save");
        save.Clicked += () =>
        {
            config.ApiBaseUrl = EmptyToNull(baseUrl.Text.ToString());
            config.ApiKeyEnvironmentVariable = EmptyToNull(apiKeyEnv.Text.ToString());
            config.DefaultModel = EmptyToNull(model.Text.ToString());
            if (Enum.TryParse<ExecutionMode>(mode.Text.ToString(), ignoreCase: true, out var parsedMode))
            {
                config.DefaultExecutionMode = parsedMode;
            }

            if (Enum.TryParse<ApprovalMode>(approval.Text.ToString(), ignoreCase: true, out var parsedApproval))
            {
                config.DefaultApprovalMode = parsedApproval;
            }

            _configurationStore.Save(_paths, config);
            _configurationResult = _configurationStore.Load(_paths);
            RefreshHeader();
            Application.RequestStop();
        };
        dialog.AddButton(save);

        var cancel = new Button("Cancel");
        cancel.Clicked += () => Application.RequestStop();
        dialog.AddButton(cancel);
        Application.Run(dialog);
    }

    private void AddSystemPrompt()
    {
        var toolDefinitions = CreateToolExecutor(_sessionId).GetToolDefinitions();
        var systemPrompt = _context.BuildSystemPrompt(
            _configurationResult.Configuration.DefaultExecutionMode,
            _configurationResult.Configuration.DefaultApprovalMode,
            toolDefinitions,
            _workspace.RootPath);

        if (!string.IsNullOrWhiteSpace(systemPrompt))
        {
            _history.Add(new ChatMessage("system", systemPrompt));
        }
    }

    private WorkspaceToolExecutor CreateToolExecutor(string? sessionId)
    {
        var config = _configurationResult.Configuration;
        return new WorkspaceToolExecutor(
            _workspace,
            config,
            _approvalStore,
            _auditLog,
            config.DefaultExecutionMode,
            config.DefaultApprovalMode,
            sessionId);
    }

    private void RememberWorkspace(string workspaceRoot)
    {
        var config = _configurationResult.Configuration;
        config.RecentWorkspaces.RemoveAll(path => string.Equals(path, workspaceRoot, StringComparison.Ordinal));
        config.RecentWorkspaces.Insert(0, workspaceRoot);
        while (config.RecentWorkspaces.Count > 10)
        {
            config.RecentWorkspaces.RemoveAt(config.RecentWorkspaces.Count - 1);
        }

        _configurationStore.Save(_paths, config);
        _configurationResult = _configurationStore.Load(_paths);
    }

    private void AppendTranscript(string role, string content)
    {
        var current = _transcript.Text.ToString();
        var prefix = string.IsNullOrWhiteSpace(current) || current == "No messages yet." || current.StartsWith("No session selected.", StringComparison.Ordinal)
            ? ""
            : current + Environment.NewLine + Environment.NewLine;
        _transcript.Text = $"{prefix}{role}: {content}";
    }

    private void AddActivity(string line)
    {
        var current = _activity.Text.ToString();
        var next = $"[{DateTimeOffset.Now:HH:mm:ss}] {line}";
        _activity.Text = string.IsNullOrWhiteSpace(current)
            ? next
            : current + Environment.NewLine + next;
    }

    private void AppendMessageEvent(string sessionId, string role, string content)
    {
        AppendRuntimeEvent(sessionId, "message", new
        {
            role,
            content
        });
    }

    private string AppendEntry(string sessionId, string? parentEntryId, string role, string content)
    {
        var entryId = $"entry-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        _sessionStore.AppendEntry(new SessionEntryRecord(
            entryId,
            parentEntryId,
            sessionId,
            DateTimeOffset.UtcNow,
            role,
            content));
        return entryId;
    }

    private void AppendRuntimeEvent(string sessionId, string kind, object payload)
    {
        _sessionStore.AppendEvent(new SessionEventRecord(
            Guid.NewGuid().ToString("N"),
            sessionId,
            DateTimeOffset.UtcNow,
            kind,
            JsonSerializer.Serialize(payload)));
    }

    private static (string Role, string Content)? TryReadMessage(SessionEventRecord sessionEvent)
    {
        try
        {
            using var document = JsonDocument.Parse(sessionEvent.PayloadJson);
            var root = document.RootElement;
            return (
                root.GetProperty("role").GetString() ?? "",
                root.GetProperty("content").GetString() ?? "");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string SanitizeArguments(string value)
    {
        if (value.Length <= 160)
        {
            return value;
        }

        return value[..160] + "...";
    }

    private static string ShortId(string value)
    {
        return value.Length <= 18 ? value : value[..18];
    }

    private static string NewSessionId()
    {
        return $"session-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
    }

    private static string? EmptyToNull(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string? ReadOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void ShowError(string message)
    {
        MessageBox.ErrorQuery("EvoLoop", message, "OK");
    }
}
