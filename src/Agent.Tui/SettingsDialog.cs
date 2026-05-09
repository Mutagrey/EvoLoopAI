using Agent.Core.Tools;
using Terminal.Gui;

internal sealed partial class TuiProgram
{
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
}
