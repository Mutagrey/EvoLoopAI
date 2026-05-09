using System.Text.Json;
using Agent.Core.Approvals;
using Agent.Core.Audit;
using Agent.Core.Configuration;
using Agent.Core.Tools;
using Agent.Core.Workspaces;
using Agent.Storage.Approvals;
using Agent.Storage.Audit;
using Agent.Tools.Approvals;
using Agent.Tools.Files;
using Agent.Tools.Patches;
using Agent.Tools.Tooling;

namespace Agent.Tools;

public sealed class WorkspaceToolExecutor : IAgentToolExecutor
{
    private const int DefaultShellTimeoutSeconds = 30;
    private const int MaxShellOutputBytes = 64 * 1024;
    private readonly WorkspaceContext _workspace;
    private readonly AgentConfiguration _configuration;
    private readonly ApprovalStore _approvalStore;
    private readonly AuditLog _auditLog;
    private readonly ExecutionMode _executionMode;
    private readonly ApprovalMode _approvalMode;
    private readonly string? _sessionId;
    private readonly ToolPolicyEngine _policyEngine = new();
    private readonly ShellCommandPolicy _shellPolicy = new();
    private readonly BundledToolResolver _toolResolver;

    public WorkspaceToolExecutor(
        WorkspaceContext workspace,
        AgentConfiguration configuration,
        ApprovalStore approvalStore,
        AuditLog auditLog,
        ExecutionMode executionMode,
        ApprovalMode approvalMode,
        string? sessionId = null,
        string? vendorRoot = null)
    {
        _workspace = workspace;
        _configuration = configuration;
        _approvalStore = approvalStore;
        _auditLog = auditLog;
        _executionMode = executionMode;
        _approvalMode = approvalMode;
        _sessionId = sessionId;
        _toolResolver = new BundledToolResolver(configuration, vendorRoot);
    }

    public IReadOnlyList<AgentToolDefinition> GetToolDefinitions()
    {
        return new[]
        {
            Tool(
                "list_files",
                "List files and directories under the selected workspace root.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = StringParameter("Workspace-relative directory to list. Defaults to workspace root."),
                    ["recursive"] = BooleanParameter("Whether to recurse into child directories."),
                    ["max_entries"] = IntegerParameter("Maximum entries to return.")
                }),
            Tool(
                "read_file",
                "Read a bounded UTF-8 text file inside the workspace.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = StringParameter("Workspace-relative file path."),
                    ["max_bytes"] = IntegerParameter("Maximum bytes to read.")
                },
                "path"),
            Tool(
                "search_files",
                "Search text files inside the workspace. Uses bundled or PATH rg when available, otherwise a .NET scanner.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["query"] = StringParameter("Text to search for."),
                    ["path"] = StringParameter("Workspace-relative directory to search. Defaults to workspace root."),
                    ["max_matches"] = IntegerParameter("Maximum matches to return.")
                },
                "query"),
            Tool(
                "write_file",
                "Create or replace a normal UTF-8 text file inside the workspace. In Balanced mode this applies immediately with diff audit; in ApprovalFirst it creates a pending approval.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = StringParameter("Workspace-relative file path."),
                    ["content"] = StringParameter("Full proposed file content.")
                },
                "path",
                "content"),
            Tool(
                "apply_patch",
                "Apply a proposed full-content text replacement inside the workspace. Use content for the complete target file content.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["path"] = StringParameter("Workspace-relative file path."),
                    ["content"] = StringParameter("Full proposed file content.")
                },
                "path",
                "content"),
            Tool(
                "propose_shell_command",
                "Request a shell command. Balanced and ApprovalFirst create a pending approval; DangerFullAccess executes after command policy checks.",
                new Dictionary<string, AgentToolParameter>
                {
                    ["command"] = StringParameter("Command to run from the workspace or cwd."),
                    ["cwd"] = StringParameter("Optional workspace-relative working directory."),
                    ["timeout_seconds"] = IntegerParameter("Optional timeout in seconds.")
                },
                "command")
        };
    }

    public async Task<AgentToolExecutionResult> ExecuteAsync(
        AgentToolInvocation invocation,
        CancellationToken cancellationToken)
    {
        try
        {
            return invocation.Name switch
            {
                "list_files" => ExecuteListFiles(invocation.ArgumentsJson),
                "read_file" => ExecuteReadFile(invocation.ArgumentsJson),
                "search_files" => await ExecuteSearchFilesAsync(invocation.ArgumentsJson, cancellationToken),
                "write_file" or "apply_patch" => ExecuteWriteFile(invocation.ArgumentsJson, invocation.Name),
                "propose_shell_command" => await ExecuteShellAsync(invocation.ArgumentsJson, cancellationToken),
                _ => AgentToolExecutionResult.Error($"Unknown tool: {invocation.Name}")
            };
        }
        catch (JsonException ex)
        {
            return AgentToolExecutionResult.Error($"Tool arguments are not valid JSON: {ex.Message}");
        }
        catch (IOException ex)
        {
            return AgentToolExecutionResult.Error($"I/O error: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return AgentToolExecutionResult.Error($"Access denied: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            return AgentToolExecutionResult.Error(ex.Message);
        }
    }

    private AgentToolExecutionResult ExecuteListFiles(string argumentsJson)
    {
        var args = ToolArguments.Parse(argumentsJson);
        var decision = Evaluate(new ToolOperation("list_files", ToolOperationKind.Read, ToolRisk.Low, MutatesWorkspace: false));
        if (decision.Kind == ToolPolicyDecisionKind.Deny)
        {
            return AgentToolExecutionResult.Error(decision.Reason);
        }

        var result = new ListFilesTool().List(
            _workspace,
            args.GetString("path"),
            args.GetBool("recursive"),
            args.GetInt("max_entries", FileToolDefaults.MaxListEntries));

        return ToToolResult(result);
    }

    private AgentToolExecutionResult ExecuteReadFile(string argumentsJson)
    {
        var args = ToolArguments.Parse(argumentsJson);
        var path = args.RequireString("path");
        var decision = Evaluate(new ToolOperation("read_file", ToolOperationKind.Read, ToolRisk.Low, MutatesWorkspace: false));
        if (decision.Kind == ToolPolicyDecisionKind.Deny)
        {
            return AgentToolExecutionResult.Error(decision.Reason);
        }

        var result = new ReadFileTool().Read(
            _workspace,
            path,
            args.GetInt("max_bytes", FileToolDefaults.MaxReadBytes));

        return ToToolResult(result);
    }

    private async Task<AgentToolExecutionResult> ExecuteSearchFilesAsync(
        string argumentsJson,
        CancellationToken cancellationToken)
    {
        var args = ToolArguments.Parse(argumentsJson);
        var query = args.RequireString("query");
        var decision = Evaluate(new ToolOperation("search_files", ToolOperationKind.Read, ToolRisk.Low, MutatesWorkspace: false));
        if (decision.Kind == ToolPolicyDecisionKind.Deny)
        {
            return AgentToolExecutionResult.Error(decision.Reason);
        }

        var result = await new SearchFilesTool(_toolResolver).SearchAsync(
            _workspace,
            query,
            args.GetString("path"),
            args.GetInt("max_matches", FileToolDefaults.MaxSearchMatches),
            cancellationToken);

        return ToToolResult(result);
    }

    private AgentToolExecutionResult ExecuteWriteFile(string argumentsJson, string toolName)
    {
        var args = ToolArguments.Parse(argumentsJson);
        var targetPath = args.RequireString("path");
        var content = args.RequireString("content");
        var operation = new ToolOperation(toolName, ToolOperationKind.Write, ToolRisk.Medium, MutatesWorkspace: true);
        var decision = Evaluate(operation);

        if (decision.Kind == ToolPolicyDecisionKind.Deny)
        {
            return AgentToolExecutionResult.Error(decision.Reason);
        }

        var service = new PatchProposalService(_approvalStore);
        var proposal = service.ProposeFileReplacement(_workspace, targetPath, content, _sessionId);

        if (!proposal.Success || proposal.Approval is null)
        {
            return AgentToolExecutionResult.Error(proposal.Error ?? "Could not create file change proposal.");
        }

        if (decision.Kind == ToolPolicyDecisionKind.RequireApproval)
        {
            Audit("file_write", "approval_created", $"approvalId={proposal.Approval.Id}; target={targetPath}");
            return AgentToolExecutionResult.FromObject(new
            {
                status = "pending_approval",
                approvalId = proposal.Approval.Id,
                proposal.Approval.TargetPaths,
                proposal.Approval.Diff
            });
        }

        var apply = new ApprovedPatchApplier(_approvalStore).Apply(_workspace, proposal.Approval.Id);
        if (!apply.Success)
        {
            Audit("file_write", "failed", apply.Error);
            return AgentToolExecutionResult.Error(apply.Error ?? "Could not apply file change.");
        }

        Audit("file_write", "auto_applied", $"approvalId={proposal.Approval.Id}; target={targetPath}");
        return AgentToolExecutionResult.FromObject(new
        {
            status = "applied",
            approvalId = proposal.Approval.Id,
            proposal.Approval.TargetPaths,
            proposal.Approval.Diff
        });
    }

    private async Task<AgentToolExecutionResult> ExecuteShellAsync(
        string argumentsJson,
        CancellationToken cancellationToken)
    {
        var args = ToolArguments.Parse(argumentsJson);
        var command = args.RequireString("command");
        var operation = new ToolOperation("propose_shell_command", ToolOperationKind.Shell, ToolRisk.Critical, MutatesWorkspace: false);
        var decision = Evaluate(operation);

        if (decision.Kind == ToolPolicyDecisionKind.Deny)
        {
            return AgentToolExecutionResult.Error(decision.Reason);
        }

        var commandDecision = _shellPolicy.Evaluate(command);
        if (!commandDecision.IsAllowed)
        {
            return AgentToolExecutionResult.Error(commandDecision.DenialReason ?? "Shell command denied.");
        }

        var workingDirectory = ResolveWorkingDirectory(args.GetString("cwd"));
        var timeoutSeconds = Math.Clamp(args.GetInt("timeout_seconds", DefaultShellTimeoutSeconds), 1, 300);

        if (decision.Kind == ToolPolicyDecisionKind.RequireApproval)
        {
            var approval = new ApprovalRequest
            {
                Id = $"shell-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}",
                OperationType = "shell",
                Status = ApprovalStatus.Pending,
                WorkspaceRoot = _workspace.RootPath,
                TargetPaths = new List<string> { ToWorkspaceRelativePath(workingDirectory) },
                Command = command,
                WorkingDirectory = ToWorkspaceRelativePath(workingDirectory),
                TimeoutSeconds = timeoutSeconds,
                RiskLevel = "critical",
                CreatedAtUtc = DateTimeOffset.UtcNow,
                SessionId = _sessionId
            };
            _approvalStore.Save(approval);
            Audit("shell", "approval_created", $"approvalId={approval.Id}; cwd={approval.WorkingDirectory}");

            return AgentToolExecutionResult.FromObject(new
            {
                status = "pending_approval",
                approvalId = approval.Id,
                approval.Command,
                approval.WorkingDirectory,
                approval.TimeoutSeconds
            });
        }

        var result = await ProcessRunner.RunShellAsync(
            command,
            workingDirectory,
            TimeSpan.FromSeconds(timeoutSeconds),
            MaxShellOutputBytes,
            cancellationToken);

        Audit("shell", result.Success ? "executed" : "failed", $"exitCode={result.ExitCode}; timedOut={result.TimedOut}");
        return AgentToolExecutionResult.FromObject(new
        {
            status = result.Success ? "completed" : "failed",
            result.ExitCode,
            result.TimedOut,
            stdout = result.StdOut,
            stderr = result.StdErr
        });
    }

    private ToolPolicyDecision Evaluate(ToolOperation operation)
    {
        return _policyEngine.Evaluate(operation, _executionMode, _approvalMode);
    }

    private static AgentToolDefinition Tool(
        string name,
        string description,
        IReadOnlyDictionary<string, AgentToolParameter> parameters,
        params string[] requiredParameters)
    {
        return new AgentToolDefinition(name, description, parameters, requiredParameters);
    }

    private static AgentToolParameter StringParameter(string description)
    {
        return new AgentToolParameter("string", description);
    }

    private static AgentToolParameter BooleanParameter(string description)
    {
        return new AgentToolParameter("boolean", description);
    }

    private static AgentToolParameter IntegerParameter(string description)
    {
        return new AgentToolParameter("integer", description);
    }

    private static AgentToolExecutionResult ToToolResult<T>(FileToolResult<T> result)
    {
        if (!result.Success)
        {
            return AgentToolExecutionResult.Error(result.Error ?? "Tool failed.");
        }

        return AgentToolExecutionResult.FromObject(new
        {
            result.Value,
            result.Truncated
        });
    }

    private string ResolveWorkingDirectory(string? cwd)
    {
        var policy = new WorkspacePathPolicy(_workspace);
        var resolution = policy.ResolveExistingPath(cwd, allowFile: false, allowDirectory: true);
        if (!resolution.IsAllowed)
        {
            throw new InvalidOperationException(resolution.DenialReason ?? "Working directory denied.");
        }

        return resolution.FullPath;
    }

    private string ToWorkspaceRelativePath(string fullPath)
    {
        return new WorkspacePathPolicy(_workspace).ToWorkspaceRelativePath(fullPath);
    }

    private void Audit(string action, string outcome, string? details)
    {
        _auditLog.Append(new AuditEventRecord(
            Id: Guid.NewGuid().ToString("N"),
            TimestampUtc: DateTimeOffset.UtcNow,
            Category: "tool",
            Action: action,
            Outcome: outcome,
            Details: details));
    }

    private sealed class ToolArguments
    {
        private readonly JsonElement _root;

        private ToolArguments(JsonElement root)
        {
            _root = root;
        }

        public static ToolArguments Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                json = "{}";
            }

            using var document = JsonDocument.Parse(json);
            return new ToolArguments(document.RootElement.Clone());
        }

        public string RequireString(string name)
        {
            var value = GetString(name);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new JsonException($"Missing required argument: {name}");
            }

            return value;
        }

        public string? GetString(string name)
        {
            return _root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        public int GetInt(string name, int defaultValue)
        {
            if (!_root.TryGetProperty(name, out var value))
            {
                return defaultValue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number)
                ? number
                : defaultValue;
        }

        public bool GetBool(string name)
        {
            if (!_root.TryGetProperty(name, out var value))
            {
                return false;
            }

            if (value.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            return value.ValueKind == JsonValueKind.String
                   && bool.TryParse(value.GetString(), out var parsed)
                   && parsed;
        }
    }
}
