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

internal sealed partial class TuiProgram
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
    private readonly List<TuiActivityEntry> _activityEntries = new();
    private readonly List<string> _sessionRows = new();
    private readonly List<string> _approvalRows = new();

    private Window _window = null!;
    private TextField _workspaceField = null!;
    private Label _workspaceSummaryLabel = null!;
    private Label _configLabel = null!;
    private Label _modeLabel = null!;
    private Label _approvalModeLabel = null!;
    private Label _sessionsMetaLabel = null!;
    private Label _chatMetaLabel = null!;
    private Label _activityMetaLabel = null!;
    private Label _approvalsMetaLabel = null!;
    private Label _diffMetaLabel = null!;
    private ListView _sessionsList = null!;
    private ListView _approvalsList = null!;
    private ListView _activityList = null!;
    private TextView _transcript = null!;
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
        TuiTheme.Apply();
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
        top.ColorScheme = TuiTheme.TopLevel;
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
        menu.ColorScheme = TuiTheme.TopLevel;
        top.Add(menu);

        _window = new Window()
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill()
        };
        TuiTheme.StyleWindow(_window);
        top.Add(_window);

        var brandLabel = new Label("EVOLOOP")
        {
            X = 1,
            Y = 0
        };
        brandLabel.ColorScheme = TuiTheme.Brand;

        var subtitleLabel = new Label("Local coding agent  /  dark terminal UI")
        {
            X = Pos.Right(brandLabel) + 2,
            Y = 0
        };
        subtitleLabel.ColorScheme = TuiTheme.Muted;

        var workspaceLabel = new Label("WORKSPACE")
        {
            X = 1,
            Y = 1
        };
        workspaceLabel.ColorScheme = TuiTheme.SectionTitle;

        _workspaceField = new TextField(_workspace.RootPath)
        {
            X = Pos.Right(workspaceLabel) + 2,
            Y = 1,
            Width = Dim.Fill(24),
            ColorScheme = TuiTheme.Input
        };
        var openButton = new Button("Open")
        {
            X = Pos.Right(_workspaceField) + 1,
            Y = 1,
            ColorScheme = TuiTheme.SecondaryButton
        };
        openButton.Clicked += () => LoadWorkspace(_workspaceField.Text.ToString() ?? ".");
        var settingsButton = new Button("Settings")
        {
            X = Pos.Right(openButton) + 1,
            Y = 1,
            ColorScheme = TuiTheme.SecondaryButton
        };
        settingsButton.Clicked += ShowSettings;

        _workspaceSummaryLabel = new Label("")
        {
            X = 1,
            Y = 2,
            Width = Dim.Fill()
        };
        _workspaceSummaryLabel.ColorScheme = TuiTheme.Muted;

        _configLabel = new Label("")
        {
            X = 1,
            Y = 3,
            Width = 28
        };
        _configLabel.ColorScheme = TuiTheme.Success;

        _modeLabel = new Label("")
        {
            X = Pos.Right(_configLabel) + 1,
            Y = 3,
            Width = 22
        };
        _modeLabel.ColorScheme = TuiTheme.Accent;

        _approvalModeLabel = new Label("")
        {
            X = Pos.Right(_modeLabel) + 1,
            Y = 3,
            Width = Dim.Fill()
        };
        _approvalModeLabel.ColorScheme = TuiTheme.Warning;

        var left = new FrameView(" Sessions ")
        {
            X = 1,
            Y = 5,
            Width = 28,
            Height = Dim.Fill(1)
        };
        TuiTheme.StylePanel(left);
        _sessionsMetaLabel = new Label("")
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill()
        };
        _sessionsMetaLabel.ColorScheme = TuiTheme.Muted;
        _sessionsList = new ListView(_sessionRows)
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill(3),
            ColorScheme = TuiTheme.Surface
        };
        _sessionsList.OpenSelectedItem += _ => LoadSelectedSession();
        var loadSession = new Button("Load")
        {
            X = 0,
            Y = Pos.Bottom(_sessionsList),
            ColorScheme = TuiTheme.SecondaryButton
        };
        loadSession.Clicked += LoadSelectedSession;
        var newSession = new Button("New")
        {
            X = Pos.Right(loadSession) + 1,
            Y = Pos.Top(loadSession),
            ColorScheme = TuiTheme.PrimaryButton
        };
        newSession.Clicked += NewSession;
        left.Add(_sessionsMetaLabel, _sessionsList, loadSession, newSession);

        var center = new FrameView(" Chat ")
        {
            X = Pos.Right(left),
            Y = 5,
            Width = Dim.Fill(38),
            Height = Dim.Fill(1)
        };
        TuiTheme.StylePanel(center);
        _chatMetaLabel = new Label("")
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill()
        };
        _chatMetaLabel.ColorScheme = TuiTheme.Muted;
        _transcript = new TextView
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = Dim.Fill(5),
            ReadOnly = true,
            WordWrap = true,
            ColorScheme = TuiTheme.Transcript
        };
        var composerLabel = new Label("MESSAGE  /  ENTER sends")
        {
            X = 0,
            Y = Pos.Bottom(_transcript) + 1
        };
        composerLabel.ColorScheme = TuiTheme.SectionTitle;
        _message = new TextField("")
        {
            X = 0,
            Y = Pos.Bottom(composerLabel),
            Width = Dim.Fill(12),
            ColorScheme = TuiTheme.Input
        };
        _message.KeyPress += async args =>
        {
            if (args.KeyEvent.Key != Key.Enter)
            {
                return;
            }

            args.Handled = true;
            await SendMessageAsync();
        };
        _sendButton = new Button("Send")
        {
            X = Pos.Right(_message) + 1,
            Y = Pos.Top(_message),
            ColorScheme = TuiTheme.PrimaryButton
        };
        _sendButton.Clicked += async () => await SendMessageAsync();
        center.Add(_chatMetaLabel, _transcript, composerLabel, _message, _sendButton);

        var right = new FrameView(" Activity ")
        {
            X = Pos.Right(center),
            Y = 5,
            Width = 37,
            Height = Dim.Fill(1)
        };
        TuiTheme.StylePanel(right);
        _activityMetaLabel = new Label("")
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill()
        };
        _activityMetaLabel.ColorScheme = TuiTheme.Muted;
        _activityList = new ListView(_activityEntries)
        {
            X = 0,
            Y = 1,
            Width = Dim.Fill(),
            Height = 8,
            ColorScheme = TuiTheme.Surface
        };
        _activityList.RowRender += args =>
        {
            if (args.Row < 0 || args.Row >= _activityEntries.Count)
            {
                return;
            }

            var entry = _activityEntries[args.Row];
            args.RowAttribute = TuiTheme.ResolveActivityAttribute(
                entry.Kind,
                args.Row == _activityList.SelectedItem,
                _activityList.HasFocus);
        };
        _approvalsMetaLabel = new Label("No pending approvals")
        {
            X = 0,
            Y = Pos.Bottom(_activityList) + 1,
            Width = Dim.Fill()
        };
        _approvalsMetaLabel.ColorScheme = TuiTheme.Warning;
        _approvalsList = new ListView(_approvalRows)
        {
            X = 0,
            Y = Pos.Bottom(_approvalsMetaLabel),
            Width = Dim.Fill(),
            Height = 5,
            ColorScheme = TuiTheme.Surface
        };
        _approvalsList.RowRender += args =>
        {
            args.RowAttribute = TuiTheme.ResolveApprovalAttribute(
                args.Row == _approvalsList.SelectedItem,
                _approvalsList.HasFocus);
        };
        var showDiff = new Button("Diff")
        {
            X = 0,
            Y = Pos.Bottom(_approvalsList),
            ColorScheme = TuiTheme.SecondaryButton
        };
        showDiff.Clicked += ShowSelectedApproval;
        var approve = new Button("Approve")
        {
            X = Pos.Right(showDiff) + 1,
            Y = Pos.Top(showDiff),
            ColorScheme = TuiTheme.PrimaryButton
        };
        approve.Clicked += () => DecideSelectedApproval(approve: true);
        var reject = new Button("Reject")
        {
            X = Pos.Right(approve) + 1,
            Y = Pos.Top(approve),
            ColorScheme = TuiTheme.Warning
        };
        reject.Clicked += () => DecideSelectedApproval(approve: false);
        _diffMetaLabel = new Label("Select an approval to inspect")
        {
            X = 0,
            Y = Pos.Bottom(showDiff) + 1,
            Width = Dim.Fill()
        };
        _diffMetaLabel.ColorScheme = TuiTheme.SectionTitle;
        _diff = new TextView
        {
            X = 0,
            Y = Pos.Bottom(_diffMetaLabel),
            Width = Dim.Fill(),
            Height = Dim.Fill(),
            ReadOnly = true,
            WordWrap = false,
            ColorScheme = TuiTheme.Surface
        };
        right.Add(_activityMetaLabel, _activityList, _approvalsMetaLabel, _approvalsList, showDiff, approve, reject, _diffMetaLabel, _diff);

        var status = new StatusBar(new[]
        {
            new StatusItem(Key.CtrlMask | Key.Q, "~^Q~ Quit", () => Application.RequestStop()),
            new StatusItem(Key.F2, "~F2~ Settings", ShowSettings),
            new StatusItem(Key.F5, "~F5~ Refresh", RefreshAll),
            new StatusItem(Key.CtrlMask | Key.N, "~^N~ New Session", NewSession),
            new StatusItem(Key.Enter, "~Enter~ Send", async () => await SendMessageAsync())
        });
        status.ColorScheme = TuiTheme.TopLevel;

        _window.Add(
            brandLabel,
            subtitleLabel,
            workspaceLabel,
            _workspaceField,
            openButton,
            settingsButton,
            _workspaceSummaryLabel,
            _configLabel,
            _modeLabel,
            _approvalModeLabel,
            left,
            center,
            right);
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
        SelectLatestSession();
        RefreshAll();
        _message.SetFocus();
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
        _workspaceSummaryLabel.Text = TuiTextFormatter.FormatWorkspaceSummary(_workspace);
        _workspaceSummaryLabel.ColorScheme = _workspace.Exists ? TuiTheme.Muted : TuiTheme.Error;
        _configLabel.Text = TuiTextFormatter.FormatConfigStatus(_configurationResult);
        _configLabel.ColorScheme = _configurationResult.Exists ? TuiTheme.Success : TuiTheme.Error;
        _modeLabel.Text = TuiTextFormatter.FormatModeStatus(config.DefaultExecutionMode);
        _modeLabel.ColorScheme = TuiTheme.Accent;
        _approvalModeLabel.Text = TuiTextFormatter.FormatApprovalStatus(config.DefaultApprovalMode);
        _approvalModeLabel.ColorScheme = config.DefaultApprovalMode == ApprovalMode.ApprovalFirst
            ? TuiTheme.Warning
            : TuiTheme.Muted;
    }

    private void RefreshSessions()
    {
        _sessions.Clear();
        _sessions.AddRange(_sessionStore.ReadSessions()
            .Where(session => string.Equals(session.WorkspaceRoot, _workspace.RootPath, StringComparison.Ordinal))
            .OrderByDescending(session => session.CreatedAtUtc));

        _sessionRows.Clear();
        _sessionRows.AddRange(_sessions.Select(TuiTextFormatter.FormatSessionRow));

        _sessionsList.SetSource(_sessionRows);
        if (_sessions.Count > 0)
        {
            var selectedIndex = Math.Max(0, _sessions.FindIndex(session => string.Equals(session.Id, _sessionId, StringComparison.Ordinal)));
            _sessionsList.SelectedItem = selectedIndex;
        }

        _sessionsMetaLabel.Text = TuiTextFormatter.FormatSessionsMeta(_sessions.Count, _sessionId);
    }

    private void RefreshApprovals()
    {
        _approvals.Clear();
        _approvals.AddRange(_approvalStore.ListPending(_workspace.RootPath)
            .OrderByDescending(approval => approval.CreatedAtUtc));

        _approvalRows.Clear();
        _approvalRows.AddRange(_approvals.Select(TuiTextFormatter.FormatApprovalRow));

        _approvalsList.SetSource(_approvalRows);
        if (_approvals.Count > 0)
        {
            if (_approvalsList.SelectedItem < 0 || _approvalsList.SelectedItem >= _approvals.Count)
            {
                _approvalsList.SelectedItem = 0;
            }
        }

        _approvalsMetaLabel.Text = TuiTextFormatter.FormatApprovalMeta(_approvals.Count);
        UpdateApprovalPreview();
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
        AddActivity($"loaded session {_sessionId}", TuiActivityKind.Info);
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
        _transcript.Text = TuiTextFormatter.FormatTranscript(Array.Empty<(string Role, string Content)>());
        AddActivity($"started session {_sessionId}", TuiActivityKind.Info);
        RefreshSessions();
        RefreshHeaderAndMeta();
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
            _transcript.Text = "No session selected.\n\nCreate a session or send a message to begin.";
            _chatMetaLabel.Text = "No active session";
            return;
        }

        var events = _sessionStore.ReadEvents(_sessionId)
            .Where(sessionEvent => sessionEvent.Kind == "message")
            .Select(TryReadMessage)
            .Where(message => message is not null)
            .Select(message => message!.Value)
            .ToArray();

        _transcript.Text = TuiTextFormatter.FormatTranscript(events);
        _chatMetaLabel.Text = TuiTextFormatter.FormatChatMeta(_sessionId, events.Length);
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
        AppendMessageEvent(_sessionId!, SessionEntryRole.User, text);
        var userEntryId = AppendEntry(_sessionId!, _activeParentEntryId, SessionEntryRole.User, text);
        _chatMetaLabel.Text = TuiTextFormatter.FormatChatMeta(_sessionId, _history.Count + 1);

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
                        AddActivity($"turn started  max tool turns {started.MaxToolTurns}", TuiActivityKind.Info);
                        AppendRuntimeEvent(_sessionId!, "turn_started", new { started.MaxToolTurns });
                        break;

                    case AgentToolLoopIteration iteration:
                        AddActivity($"loop {iteration.TurnIndex}/{iteration.MaxToolTurns}", TuiActivityKind.Muted);
                        AppendRuntimeEvent(_sessionId!, "tool_loop_iteration", new { iteration.TurnIndex, iteration.MaxToolTurns });
                        break;

                    case AgentAssistantTextDelta delta:
                        assistantText += delta.Text;
                        break;

                    case AgentToolCallObserved observed:
                        AddActivity($"tool requested  {observed.Name ?? "unknown"}", TuiActivityKind.Tool);
                        AppendRuntimeEvent(_sessionId!, "tool_call_observed", new
                        {
                            observed.Index,
                            observed.Id,
                            observed.Name,
                            observed.ArgumentsDelta
                        });
                        break;

                    case AgentToolCallStarted started:
                        AddActivity($"running {started.Name}  {SanitizeArguments(started.ArgumentsJson)}", TuiActivityKind.Tool);
                        AppendRuntimeEvent(_sessionId!, "tool_call_started", new
                        {
                            started.Id,
                            started.Name,
                            started.ArgumentsJson
                        });
                        break;

                    case AgentToolCallCompleted completed:
                        AddActivity(
                            $"{completed.Name} success={completed.Success}",
                            completed.Success ? TuiActivityKind.Success : TuiActivityKind.Error);
                        AppendRuntimeEvent(_sessionId!, "tool_result", new
                        {
                            completed.Id,
                            completed.Name,
                            completed.Success,
                            completed.Content
                        });
                        break;

                    case AgentApprovalCreated approval:
                        AddActivity($"waiting approval  {approval.ApprovalId}", TuiActivityKind.Warning);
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
                        var stopParentEntryId = userEntryId;
                        if (!string.IsNullOrWhiteSpace(assistantText))
                        {
                            AppendTranscript("assistant", assistantText);
                            _history.Add(new ChatMessage(SessionEntryRole.User, text));
                            _history.Add(new ChatMessage(SessionEntryRole.Assistant, assistantText));
                            AppendMessageEvent(_sessionId!, SessionEntryRole.Assistant, assistantText);
                            stopParentEntryId = AppendEntry(_sessionId!, userEntryId, SessionEntryRole.Assistant, assistantText);
                        }
                        else
                        {
                            AppendTranscript("assistant", $"[{completed.StopReason}]");
                        }
                        _activeParentEntryId = SessionEventWriter.AppendTurnStopEntry(
                            _sessionStore,
                            _sessionId!,
                            stopParentEntryId,
                            completed.StopReason);
                        AppendRuntimeEvent(_sessionId!, "turn_completed", new { completed.StopReason });
                        AddActivity($"turn stopped  {completed.StopReason}",
                            completed.StopReason == "completed" ? TuiActivityKind.Success : TuiActivityKind.Warning);
                        break;

                    case AgentRuntimeError error:
                        AddActivity($"model error  {error.Message}", TuiActivityKind.Error);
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
            LoadTranscript();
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
        _diff.Text = TuiTextFormatter.FormatApprovalPreview(approval);
        _diffMetaLabel.Text = TuiTextFormatter.FormatPreviewMeta(approval);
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

        AddActivity(result.Message, approve ? TuiActivityKind.Success : TuiActivityKind.Warning);
        RefreshApprovals();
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
            _history.Add(new ChatMessage(SessionEntryRole.System, systemPrompt));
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

    private void AppendTranscript(string role, string content)
    {
        var current = _transcript.Text.ToString();
        var nextBlock = TuiTextFormatter.FormatTranscriptMessage(role, content);
        var prefix = string.IsNullOrWhiteSpace(current) ||
            current.StartsWith("No messages yet.", StringComparison.Ordinal) ||
            current.StartsWith("No session selected.", StringComparison.Ordinal)
            ? ""
            : current + Environment.NewLine + Environment.NewLine;
        _transcript.Text = $"{prefix}{nextBlock}";
    }

    private void AddActivity(string line, TuiActivityKind kind)
    {
        _activityEntries.Add(new TuiActivityEntry(
            TuiTextFormatter.FormatActivityLine(DateTimeOffset.Now, kind, line),
            kind));
        while (_activityEntries.Count > 200)
        {
            _activityEntries.RemoveAt(0);
        }

        _activityList.SetSource(_activityEntries);
        _activityList.SelectedItem = Math.Max(0, _activityEntries.Count - 1);
        _activityMetaLabel.Text = TuiTextFormatter.FormatActivityMeta(_activityEntries.Count);
    }

    private void UpdateApprovalPreview()
    {
        if (_approvals.Count == 0 || _approvalsList.SelectedItem < 0 || _approvalsList.SelectedItem >= _approvals.Count)
        {
            _diff.Text = "No pending approvals.";
            _diffMetaLabel.Text = TuiTextFormatter.FormatPreviewMeta(null);
            return;
        }

        var approval = _approvals[_approvalsList.SelectedItem];
        _diff.Text = TuiTextFormatter.FormatApprovalPreview(approval);
        _diffMetaLabel.Text = TuiTextFormatter.FormatPreviewMeta(approval);
    }

    private void RefreshHeaderAndMeta()
    {
        RefreshHeader();
        LoadTranscript();
    }

    private static string SanitizeArguments(string value)
    {
        if (value.Length <= 160)
        {
            return value;
        }

        return value[..160] + "...";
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
