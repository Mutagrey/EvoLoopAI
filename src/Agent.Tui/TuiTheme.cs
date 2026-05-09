using Terminal.Gui;

internal static class TuiTheme
{
    public static ColorScheme TopLevel { get; } = CreateScheme(
        normalForeground: Color.Gray,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Black,
        hotForeground: Color.BrightCyan,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Surface { get; } = CreateScheme(
        normalForeground: Color.Gray,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Black,
        hotForeground: Color.BrightCyan,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme SectionTitle { get; } = CreateScheme(
        normalForeground: Color.BrightCyan,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Black,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Brand { get; } = CreateScheme(
        normalForeground: Color.White,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Black,
        hotForeground: Color.BrightCyan,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Muted { get; } = CreateScheme(
        normalForeground: Color.DarkGray,
        normalBackground: Color.Black,
        focusForeground: Color.Gray,
        focusBackground: Color.Black,
        hotForeground: Color.Gray,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Transcript { get; } = CreateScheme(
        normalForeground: Color.White,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Black,
        hotForeground: Color.BrightCyan,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Input { get; } = CreateScheme(
        normalForeground: Color.White,
        normalBackground: Color.Black,
        focusForeground: Color.Black,
        focusBackground: Color.Gray,
        hotForeground: Color.BrightCyan,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme PrimaryButton { get; } = CreateScheme(
        normalForeground: Color.BrightCyan,
        normalBackground: Color.Black,
        focusForeground: Color.Black,
        focusBackground: Color.BrightCyan,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme SecondaryButton { get; } = CreateScheme(
        normalForeground: Color.Gray,
        normalBackground: Color.Black,
        focusForeground: Color.Black,
        focusBackground: Color.Gray,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Success { get; } = CreateScheme(
        normalForeground: Color.BrightGreen,
        normalBackground: Color.Black,
        focusForeground: Color.Black,
        focusBackground: Color.BrightGreen,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Warning { get; } = CreateScheme(
        normalForeground: Color.BrightYellow,
        normalBackground: Color.Black,
        focusForeground: Color.Black,
        focusBackground: Color.BrightYellow,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Error { get; } = CreateScheme(
        normalForeground: Color.BrightRed,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Red,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static ColorScheme Accent { get; } = CreateScheme(
        normalForeground: Color.BrightBlue,
        normalBackground: Color.Black,
        focusForeground: Color.White,
        focusBackground: Color.Blue,
        hotForeground: Color.White,
        hotBackground: Color.Black,
        disabledForeground: Color.DarkGray,
        disabledBackground: Color.Black);

    public static void Apply()
    {
        Colors.TopLevel = TopLevel;
        Colors.Base = Surface;
        Colors.Dialog = Surface;
        Colors.Menu = TopLevel;
        Colors.Error = Error;
    }

    public static void StyleWindow(Window window)
    {
        window.ColorScheme = TopLevel;
        window.Border = new Border
        {
            BorderStyle = BorderStyle.None,
            Background = Color.Black,
            BorderBrush = Color.Black
        };
    }

    public static void StylePanel(FrameView panel)
    {
        panel.ColorScheme = Surface;
        panel.Border = new Border
        {
            BorderStyle = BorderStyle.Rounded,
            Background = Color.Black,
            BorderBrush = Color.DarkGray
        };
    }

    public static void StyleDialog(Dialog dialog)
    {
        dialog.ColorScheme = Surface;
        dialog.Border = new Border
        {
            BorderStyle = BorderStyle.Rounded,
            Background = Color.Black,
            BorderBrush = Color.DarkGray
        };
    }

    public static Terminal.Gui.Attribute ResolveActivityAttribute(TuiActivityKind kind, bool isSelected, bool hasFocus)
    {
        var scheme = kind switch
        {
            TuiActivityKind.Success => Success,
            TuiActivityKind.Warning => Warning,
            TuiActivityKind.Error => Error,
            TuiActivityKind.Tool => Accent,
            TuiActivityKind.Muted => Muted,
            _ => Surface
        };

        if (!isSelected)
        {
            return scheme.Normal;
        }

        return hasFocus ? scheme.Focus : scheme.HotNormal;
    }

    public static Terminal.Gui.Attribute ResolveApprovalAttribute(bool isSelected, bool hasFocus)
    {
        if (!isSelected)
        {
            return Warning.Normal;
        }

        return hasFocus ? Warning.Focus : Warning.HotNormal;
    }

    private static ColorScheme CreateScheme(
        Color normalForeground,
        Color normalBackground,
        Color focusForeground,
        Color focusBackground,
        Color hotForeground,
        Color hotBackground,
        Color disabledForeground,
        Color disabledBackground)
    {
        return new ColorScheme
        {
            Normal = Terminal.Gui.Attribute.Make(normalForeground, normalBackground),
            Focus = Terminal.Gui.Attribute.Make(focusForeground, focusBackground),
            HotNormal = Terminal.Gui.Attribute.Make(hotForeground, hotBackground),
            HotFocus = Terminal.Gui.Attribute.Make(hotForeground, focusBackground),
            Disabled = Terminal.Gui.Attribute.Make(disabledForeground, disabledBackground)
        };
    }
}
