using Agent.Core.Tools;
using Terminal.Gui;

internal sealed partial class TuiProgram
{
    private void ShowSettings()
    {
        var config = _configurationResult.Configuration;
        var dialog = new Dialog(" Settings ", 84, 22);
        TuiTheme.StyleDialog(dialog);
        dialog.ButtonAlignment = Dialog.ButtonAlignments.Right;

        var title = new Label("Connection and execution defaults")
        {
            X = 1,
            Y = 0,
            Width = 76,
            ColorScheme = TuiTheme.Brand
        };
        var subtitle = new Label("The agent stores endpoint, model, and policy references. API keys stay in environment variables.")
        {
            X = 1,
            Y = 1,
            Width = 76,
            ColorScheme = TuiTheme.Muted
        };

        var baseUrl = new TextField(config.ApiBaseUrl ?? "")
        {
            X = 22,
            Y = 4,
            Width = 56,
            ColorScheme = TuiTheme.Input
        };
        var apiKeyEnv = new TextField(config.ApiKeyEnvironmentVariable ?? "")
        {
            X = 22,
            Y = 6,
            Width = 56,
            ColorScheme = TuiTheme.Input
        };
        var model = new TextField(config.DefaultModel ?? "")
        {
            X = 22,
            Y = 8,
            Width = 56,
            ColorScheme = TuiTheme.Input
        };
        var mode = new TextField(config.DefaultExecutionMode.ToString())
        {
            X = 22,
            Y = 10,
            Width = 24,
            ColorScheme = TuiTheme.Input
        };
        var approval = new TextField(config.DefaultApprovalMode.ToString())
        {
            X = 22,
            Y = 12,
            Width = 24,
            ColorScheme = TuiTheme.Input
        };
        var warning = new Label(TuiTextFormatter.FormatWarningText(_configurationResult.Warning))
        {
            X = 1,
            Y = 15,
            Width = 76,
            Height = 2,
            ColorScheme = string.IsNullOrWhiteSpace(_configurationResult.Warning) ? TuiTheme.Muted : TuiTheme.Warning
        };

        dialog.Add(
            title,
            subtitle,
            new Label("API base URL") { X = 1, Y = 4, ColorScheme = TuiTheme.SectionTitle },
            baseUrl,
            new Label("API key env var") { X = 1, Y = 6, ColorScheme = TuiTheme.SectionTitle },
            apiKeyEnv,
            new Label("Model") { X = 1, Y = 8, ColorScheme = TuiTheme.SectionTitle },
            model,
            new Label("Mode") { X = 1, Y = 10, ColorScheme = TuiTheme.SectionTitle },
            mode,
            new Label("Approval") { X = 1, Y = 12, ColorScheme = TuiTheme.SectionTitle },
            approval,
            warning);

        var save = new Button("Save");
        save.ColorScheme = TuiTheme.PrimaryButton;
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
        cancel.ColorScheme = TuiTheme.SecondaryButton;
        cancel.Clicked += () => Application.RequestStop();
        dialog.AddButton(cancel);
        Application.Run(dialog);
    }
}
