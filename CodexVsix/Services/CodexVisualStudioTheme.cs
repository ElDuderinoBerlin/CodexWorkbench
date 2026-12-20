using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;

namespace CodexVsix.Services;

internal sealed class CodexVisualStudioTheme
{
    private CodexVisualStudioTheme(string id, string variant, IReadOnlyDictionary<string, string> colors)
    {
        Id = id;
        Variant = variant;
        Colors = colors;
    }

    public string Id { get; }

    public string Variant { get; }

    public IReadOnlyDictionary<string, string> Colors { get; }

    internal static CodexVisualStudioTheme Create(
        string id,
        string variant,
        IReadOnlyDictionary<string, string> colors)
    {
        return new CodexVisualStudioTheme(id, variant, colors);
    }

    public static CodexVisualStudioTheme Capture()
    {
        var application = System.Windows.Application.Current;
        var family = application?.TryFindResource(VsFonts.EnvironmentFontFamilyKey) as FontFamily;
        var size = application?.TryFindResource(VsFonts.EnvironmentFontSizeKey) as double?;
        var background = GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey, Color.FromRgb(32, 32, 32));
        var foreground = GetThemedColor(EnvironmentColors.ToolWindowTextColorKey, System.Windows.Media.Colors.White);
        var accent = GetThemedColor(EnvironmentColors.PanelHyperlinkColorKey, Color.FromRgb(0, 122, 204));
        var surface = GetThemedColor(EnvironmentColors.CommandBarMenuBackgroundGradientBeginColorKey, Blend(background, foreground, 0.08d));
        var border = GetThemedColor(EnvironmentColors.ToolWindowBorderColorKey, Blend(background, foreground, 0.18d));
        var input = GetThemedColor(CommonControlsColors.TextBoxBackgroundColorKey, surface);
        var hover = GetThemedColor(EnvironmentColors.CommandBarMenuItemMouseOverColorKey, Blend(background, foreground, 0.12d));

        return CreateFromPalette(new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["--vscode-sideBar-background"] = background,
            ["--vscode-foreground"] = foreground,
            ["--vscode-sideBar-foreground"] = GetThemedColor(EnvironmentColors.PanelTextColorKey, foreground),
            ["--vscode-descriptionForeground"] = GetThemedColor(EnvironmentColors.SystemGrayTextColorKey, Blend(background, foreground, 0.62d)),
            ["--vscode-panel-border"] = border,
            ["--vscode-dropdown-background"] = surface,
            ["--vscode-dropdown-foreground"] = GetThemedColor(EnvironmentColors.CommandBarTextActiveColorKey, foreground),
            ["--vscode-dropdown-border"] = GetThemedColor(EnvironmentColors.CommandBarMenuBorderColorKey, border),
            ["--vscode-button-background"] = GetThemedColor(CommonControlsColors.ButtonDefaultColorKey, accent),
            ["--vscode-button-foreground"] = GetThemedColor(CommonControlsColors.ButtonDefaultTextColorKey, foreground),
            ["--vscode-button-secondaryBackground"] = GetThemedColor(CommonControlsColors.ButtonColorKey, surface),
            ["--vscode-button-secondaryForeground"] = GetThemedColor(CommonControlsColors.ButtonTextColorKey, foreground),
            ["--vscode-button-secondaryHoverBackground"] = GetThemedColor(CommonControlsColors.ButtonHoverColorKey, hover),
            ["--vscode-button-border"] = GetThemedColor(CommonControlsColors.ButtonBorderColorKey, border),
            ["--vscode-input-background"] = input,
            ["--vscode-input-foreground"] = GetThemedColor(CommonControlsColors.TextBoxTextColorKey, foreground),
            ["--vscode-input-border"] = GetThemedColor(CommonControlsColors.TextBoxBorderColorKey, border),
            ["--vscode-input-placeholderForeground"] = GetThemedColor(CommonControlsColors.TextBoxWatermarkColorKey, foreground),
            ["--vscode-focusBorder"] = GetThemedColor(CommonControlsColors.FocusVisualColorKey, accent),
            ["--vscode-textLink-foreground"] = accent,
            ["--vscode-textLink-activeForeground"] = GetThemedColor(EnvironmentColors.PanelHyperlinkHoverColorKey, accent),
            ["--vscode-textCodeBlock-background"] = GetThemedColor(EnvironmentColors.ToolWindowCodeBlockBackgroundColorKey, surface),
            ["--vscode-list-hoverBackground"] = hover,
            ["--vscode-list-hoverForeground"] = GetThemedColor(EnvironmentColors.CommandBarMenuItemMouseOverTextColorKey, foreground),
            ["--vscode-list-activeSelectionBackground"] = GetThemedColor(TreeViewColors.SelectedItemActiveColorKey, Blend(background, accent, 0.35d)),
            ["--vscode-list-activeSelectionForeground"] = GetThemedColor(TreeViewColors.SelectedItemActiveTextColorKey, foreground),
            ["--vscode-scrollbarSlider-background"] = GetThemedColor(EnvironmentColors.ScrollBarThumbBackgroundColorKey, Blend(background, foreground, 0.22d)),
            ["--vscode-scrollbarSlider-hoverBackground"] = GetThemedColor(EnvironmentColors.ScrollBarThumbMouseOverBackgroundColorKey, Blend(background, foreground, 0.32d)),
            ["--vscode-scrollbarSlider-activeBackground"] = GetThemedColor(EnvironmentColors.ScrollBarThumbPressedBackgroundColorKey, accent),
            ["--vscode-editorHoverWidget-background"] = GetThemedColor(EnvironmentColors.ToolTipColorKey, surface),
            ["--vscode-editorHoverWidget-foreground"] = GetThemedColor(EnvironmentColors.ToolTipTextColorKey, foreground),
            ["--vscode-editorHoverWidget-border"] = GetThemedColor(EnvironmentColors.ToolTipBorderColorKey, border),
            ["--vscode-errorForeground"] = GetThemedColor(EnvironmentColors.ToolWindowValidationErrorTextColorKey, Color.FromRgb(244, 135, 113)),
            ["--vscode-inputValidation-errorBorder"] = GetThemedColor(EnvironmentColors.ToolWindowValidationErrorBorderColorKey, Color.FromRgb(168, 38, 13)),
            ["--vscode-checkbox-background"] = GetThemedColor(CommonControlsColors.CheckBoxBackgroundColorKey, input),
            ["--vscode-checkbox-border"] = GetThemedColor(CommonControlsColors.CheckBoxBorderColorKey, border),
            ["--vscode-checkbox-foreground"] = GetThemedColor(CommonControlsColors.CheckBoxTextColorKey, foreground)
        }, family?.Source, size);
    }

    internal static CodexVisualStudioTheme CreateFromPalette(
        IReadOnlyDictionary<string, Color> captured,
        string? environmentFontFamily = null,
        double? environmentFontSize = null)
    {
        Color Read(string name, Color fallback)
        {
            if (!captured.TryGetValue(name, out var value) || value.A == 0) return fallback;
            return value.A == byte.MaxValue ? value : Blend(fallback, value, value.A / 255d);
        }

        var background = Read("--vscode-sideBar-background", Color.FromRgb(32, 32, 32));
        var isDark = ContrastRatio(System.Windows.Media.Colors.White, background)
            >= ContrastRatio(System.Windows.Media.Colors.Black, background);
        var foreground = EnsureContrast(Read("--vscode-foreground",
            isDark ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black), background, 4.5d);
        var muted = EnsureContrast(Read("--vscode-descriptionForeground", Blend(background, foreground, 0.65d)), background, 3d);
        var border = Read("--vscode-panel-border", Blend(background, foreground, 0.18d));
        var surface = Read("--vscode-dropdown-background", Blend(background, foreground, 0.08d));
        var surfaceText = EnsureContrast(Read("--vscode-dropdown-foreground", foreground), surface, 4.5d);
        var input = Read("--vscode-input-background", surface);
        var inputText = EnsureContrast(Read("--vscode-input-foreground", foreground), input, 4.5d);
        var watermark = EnsureContrast(Read("--vscode-input-placeholderForeground", muted), input, 3d);
        var accent = EnsureContrast(Read("--vscode-textLink-foreground", Color.FromRgb(0, 122, 204)), background, 4.5d);
        var primary = Read("--vscode-button-background", accent);
        var primaryText = EnsureContrast(Read("--vscode-button-foreground", foreground), primary, 4.5d);
        var secondary = Read("--vscode-button-secondaryBackground", surface);
        var secondaryText = EnsureContrast(Read("--vscode-button-secondaryForeground", foreground), secondary, 4.5d);
        var hover = Read("--vscode-list-hoverBackground", Blend(background, foreground, 0.12d));
        var hoverText = EnsureContrast(Read("--vscode-list-hoverForeground", foreground), hover, 4.5d);
        var selection = Read("--vscode-list-activeSelectionBackground", Blend(background, accent, 0.35d));
        var selectionText = EnsureContrast(Read("--vscode-list-activeSelectionForeground", foreground), selection, 4.5d);
        var tooltip = Read("--vscode-editorHoverWidget-background", surface);
        var tooltipText = EnsureContrast(Read("--vscode-editorHoverWidget-foreground", foreground), tooltip, 4.5d);
        var error = EnsureContrast(Read("--vscode-errorForeground", isDark ? Color.FromRgb(244, 135, 113) : Color.FromRgb(161, 38, 13)), background, 4.5d);
        var success = EnsureContrast(isDark ? Color.FromRgb(137, 209, 133) : Color.FromRgb(22, 111, 51), background, 4.5d);
        var warning = EnsureContrast(isDark ? Color.FromRgb(234, 179, 8) : Color.FromRgb(166, 100, 0), background, 4.5d);
        var scrollbar = Read("--vscode-scrollbarSlider-background", Blend(background, foreground, 0.22d));
        var code = Read("--vscode-textCodeBlock-background", surface);

        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in captured) colors[pair.Key] = ToCss(pair.Value);
        void Set(string name, Color color) => colors[name] = ToCss(color);
        Set("--vscode-foreground", foreground);
        Set("--vscode-descriptionForeground", muted);
        Set("--vscode-disabledForeground", muted);
        Set("--vscode-errorForeground", error);
        Set("--vscode-focusBorder", Read("--vscode-focusBorder", accent));
        Set("--vscode-icon-foreground", muted);
        Set("--vscode-editor-background", background);
        Set("--vscode-editor-foreground", foreground);
        Set("--vscode-sideBar-background", background);
        Set("--vscode-sideBar-foreground", EnsureContrast(Read("--vscode-sideBar-foreground", foreground), background, 4.5d));
        Set("--vscode-panel-background", background);
        Set("--vscode-panel-border", border);
        Set("--vscode-dropdown-background", surface);
        Set("--vscode-dropdown-foreground", surfaceText);
        Set("--vscode-dropdown-border", Read("--vscode-dropdown-border", border));
        Set("--vscode-button-background", primary);
        Set("--vscode-button-foreground", primaryText);
        Set("--vscode-button-hoverBackground", EnsureContrast(
            Blend(primary, primaryText, 0.10d), primaryText, 4.5d));
        Set("--vscode-button-secondaryBackground", secondary);
        Set("--vscode-button-secondaryForeground", secondaryText);
        Set("--vscode-button-secondaryHoverBackground", EnsureContrast(
            Read("--vscode-button-secondaryHoverBackground", hover), secondaryText, 4.5d));
        Set("--vscode-button-border", Read("--vscode-button-border", border));
        Set("--vscode-input-background", input);
        Set("--vscode-input-foreground", inputText);
        Set("--vscode-input-border", Read("--vscode-input-border", border));
        Set("--vscode-input-placeholderForeground", watermark);
        Set("--vscode-textLink-foreground", accent);
        Set("--vscode-textLink-activeForeground", EnsureContrast(Read("--vscode-textLink-activeForeground", accent), background, 4.5d));
        Set("--vscode-textPreformat-foreground", EnsureContrast(foreground, code, 4.5d));
        Set("--vscode-textPreformat-background", code);
        Set("--vscode-textCodeBlock-background", code);
        Set("--vscode-badge-background", primary);
        Set("--vscode-badge-foreground", primaryText);
        Set("--vscode-list-hoverBackground", hover);
        Set("--vscode-list-hoverForeground", hoverText);
        Set("--vscode-list-activeSelectionBackground", selection);
        Set("--vscode-list-activeSelectionForeground", selectionText);
        Set("--vscode-list-focusBackground", selection);
        Set("--vscode-list-focusForeground", selectionText);
        Set("--vscode-list-highlightForeground", accent);
        Set("--vscode-scrollbarSlider-background", scrollbar);
        Set("--vscode-scrollbarSlider-hoverBackground", Read("--vscode-scrollbarSlider-hoverBackground", Blend(background, foreground, 0.32d)));
        Set("--vscode-scrollbarSlider-activeBackground", Read("--vscode-scrollbarSlider-activeBackground", accent));
        Set("--vscode-editorWidget-background", surface);
        Set("--vscode-editorWidget-foreground", surfaceText);
        Set("--vscode-editorWidget-border", Read("--vscode-dropdown-border", border));
        Set("--vscode-editorHoverWidget-background", tooltip);
        Set("--vscode-editorHoverWidget-foreground", tooltipText);
        Set("--vscode-editorHoverWidget-border", Read("--vscode-editorHoverWidget-border", border));
        Set("--vscode-toolbar-hoverBackground", hover);
        Set("--vscode-inputValidation-infoBackground", Blend(background, accent, 0.16d));
        Set("--vscode-inputValidation-infoBorder", Blend(background, accent, 0.45d));
        Set("--vscode-inputValidation-warningBackground", Blend(background, warning, 0.12d));
        Set("--vscode-inputValidation-warningBorder", Blend(background, warning, 0.55d));
        Set("--vscode-inputValidation-errorBackground", Blend(background, error, 0.12d));
        Set("--vscode-inputValidation-errorBorder", Read("--vscode-inputValidation-errorBorder", error));
        Set("--color-background-status-success", Blend(background, success, 0.12d));
        Set("--vscode-progressBar-background", accent);
        Set("--vscode-activityBarBadge-background", primary);
        Set("--vscode-activityBarBadge-foreground", primaryText);
        var checkbox = Read("--vscode-checkbox-background", input);
        Set("--vscode-checkbox-background", checkbox);
        Set("--vscode-checkbox-border", Read("--vscode-checkbox-border", border));
        Set("--vscode-checkbox-foreground", EnsureContrast(Read("--vscode-checkbox-foreground", foreground), checkbox, 4.5d));
        Set("--vscode-menu-background", surface);
        Set("--vscode-menu-foreground", surfaceText);
        Set("--vscode-menu-border", Read("--vscode-dropdown-border", border));
        Set("--vscode-menu-selectionBackground", hover);
        Set("--vscode-menu-selectionForeground", hoverText);
        Set("--vscode-menubar-selectionBackground", hover);
        Set("--vscode-menubar-selectionForeground", hoverText);
        Set("--vscode-editorError-foreground", error);
        Set("--vscode-editorWarning-foreground", warning);
        Set("--vscode-editorInfo-foreground", accent);
        Set("--vscode-charts-green", success);
        Set("--vscode-charts-red", error);
        Set("--vscode-charts-yellow", warning);
        Set("--vscode-charts-orange", warning);
        Set("--vscode-charts-blue", accent);
        Set("--vscode-charts-purple", accent);
        Set("--vscode-gitDecoration-addedResourceForeground", success);
        Set("--vscode-gitDecoration-deletedResourceForeground", error);
        Set("--vscode-gitDecoration-modifiedResourceForeground", warning);
        Set("--vscode-terminal-background", background);
        Set("--vscode-terminal-foreground", foreground);
        Set("--vscode-terminal-border", border);
        Set("--vscode-widget-border", border);
        Set("--vscode-editorGroup-dropBackground", selection);
        Set("--vscode-editorGroup-dropIntoPromptForeground", selectionText);
        Set("--vscode-editorGroup-dropIntoPromptBackground", selection);
        Set("--vscode-radio-activeForeground", selectionText);
        Set("--vscode-list-focusOutline", Read("--vscode-focusBorder", accent));
        Set("--vscode-list-activeSelectionIconForeground", selectionText);

        AddCodexAliases(colors);
        // WPF device-independent units and CSS pixels both use 96 units per inch.
        // WebView2 applies monitor scaling itself. Leave monospace code styles alone.
        var family = environmentFontFamily?.Trim();
        if (string.IsNullOrEmpty(family) || !Regex.IsMatch(family, @"\A[\p{L}\p{M}\p{N} ._'-]+\z"))
            family = "Segoe UI";
        var size = environmentFontSize is > 0 and < double.PositiveInfinity ? environmentFontSize.Value : 12d;
        colors["--vscode-font-family"] = "\"" + family + "\",sans-serif";
        colors["--font-sans"] = "var(--vscode-font-family)";
        colors["--vscode-font-weight"] = "400";
        colors["--vscode-font-size"] = size.ToString("0.###", CultureInfo.InvariantCulture) + "px";
        colors["--text-base"] = "var(--vscode-font-size)";
        colors["--vscode-chat-font-size"] = "var(--vscode-font-size)";
        colors["--codex-chat-font-size"] = "var(--vscode-chat-font-size)";
        var variant = isDark ? "dark" : "light";
        var id = string.Format(CultureInfo.InvariantCulture,
            "visual-studio-{0}-{1:X2}{2:X2}{3:X2}-{4:X2}{5:X2}{6:X2}",
            variant, background.R, background.G, background.B, accent.R, accent.G, accent.B);
        return new CodexVisualStudioTheme(id, variant, colors);
    }

    public JObject ToMessage()
    {
        return new JObject
        {
            ["type"] = "theme-updated",
            ["theme"] = new JObject
            {
                ["id"] = Id,
                ["type"] = Variant,
                ["variant"] = Variant,
                ["colors"] = JObject.FromObject(Colors)
            }
        };
    }

    internal const string PaletteSelector = ":root,body,#root,.app-theme,.electron-dark,.electron-light,[data-codex-window-type]";

    public string ToCss()
    {
        var builder = new StringBuilder();
        builder.Append(PaletteSelector).Append("{color-scheme:").Append(Variant).Append("!important;");
        foreach (var pair in Colors)
        {
            builder.Append(pair.Key).Append(':').Append(pair.Value).Append("!important;");
        }

        builder.Append("}")
            .Append("html,body,#root{background:var(--vscode-sideBar-background)!important;color:var(--vscode-foreground);}")
            .Append("body{font-size:var(--vscode-font-size,13px);}");
        return builder.ToString();
    }

    private static void AddCodexAliases(IDictionary<string, string> colors)
    {
        AddAlias(colors, "--token-foreground", "--vscode-foreground");
        AddAlias(colors, "--token-text-primary", "--vscode-foreground");
        AddAlias(colors, "--token-text-secondary", "--vscode-descriptionForeground");
        AddAlias(colors, "--token-text-tertiary", "--vscode-disabledForeground");
        AddAlias(colors, "--token-text-quaternary", "--vscode-disabledForeground");
        AddAlias(colors, "--token-description-foreground", "--vscode-descriptionForeground");
        AddAlias(colors, "--token-side-bar-background", "--vscode-sideBar-background");
        AddAlias(colors, "--token-dropdown-background", "--vscode-dropdown-background");
        AddAlias(colors, "--token-main-surface-primary", "--vscode-editor-background");
        AddAlias(colors, "--token-main-surface-secondary", "--vscode-panel-background");
        AddAlias(colors, "--token-main-surface-tertiary", "--vscode-editorWidget-background");
        AddAlias(colors, "--token-border", "--vscode-panel-border");
        AddAlias(colors, "--token-border-default", "--vscode-panel-border");
        AddAlias(colors, "--token-border-light", "--vscode-editorWidget-border");
        AddAlias(colors, "--token-border-medium", "--vscode-editorWidget-border");
        AddAlias(colors, "--token-button-secondary-hover-background", "--vscode-button-secondaryHoverBackground");
        AddAlias(colors, "--color-text-foreground", "--vscode-foreground");
        AddAlias(colors, "--color-text-foreground-secondary", "--vscode-descriptionForeground");
        AddAlias(colors, "--color-text-foreground-tertiary", "--vscode-disabledForeground");
        AddAlias(colors, "--color-text-error", "--vscode-errorForeground");
        AddAlias(colors, "--color-text-accent", "--vscode-textLink-foreground");
        AddAlias(colors, "--color-icon-primary", "--vscode-icon-foreground");
        AddAlias(colors, "--color-border-focus", "--vscode-focusBorder");
        AddAlias(colors, "--color-border", "--vscode-panel-border");
        AddAlias(colors, "--color-border-light", "--vscode-editorWidget-border");
        AddAlias(colors, "--color-border-heavy", "--vscode-panel-border");
        AddAlias(colors, "--color-background-surface", "--vscode-editor-background");
        AddAlias(colors, "--color-background-surface-under", "--vscode-sideBar-background");
        AddAlias(colors, "--color-background-editor-opaque", "--vscode-input-background");
        AddAlias(colors, "--color-background-elevated-primary", "--vscode-editorWidget-background");
        AddAlias(colors, "--color-background-elevated-primary-opaque", "--vscode-editorWidget-background");
        AddAlias(colors, "--color-background-elevated-secondary", "--vscode-button-secondaryBackground");
        AddAlias(colors, "--color-background-status-error", "--vscode-inputValidation-errorBackground");
        AddAlias(colors, "--color-background-status-warning", "--vscode-inputValidation-warningBackground");
        AddAlias(colors, "--color-accent-red", "--vscode-errorForeground");
        AddAlias(colors, "--color-accent-blue", "--vscode-focusBorder");
        AddAlias(colors, "--color-accent-purple", "--vscode-textLink-foreground");
        AddAlias(colors, "--color-accent-yellow", "--vscode-charts-yellow");
        AddAlias(colors, "--color-accent-green", "--vscode-charts-green");
        AddAlias(colors, "--color-accent-orange", "--vscode-charts-orange");
        AddAlias(colors, "--color-text-success", "--vscode-charts-green");
        AddAlias(colors, "--color-text-warning", "--vscode-charts-yellow");
        AddAlias(colors, "--color-icon-success", "--vscode-charts-green");
        AddAlias(colors, "--color-icon-warning", "--vscode-charts-yellow");
        AddAlias(colors, "--color-icon-error", "--vscode-errorForeground");
        AddAlias(colors, "--color-icon-accent", "--vscode-textLink-foreground");
        AddAlias(colors, "--color-icon-secondary", "--vscode-descriptionForeground");
        AddAlias(colors, "--color-icon-tertiary", "--vscode-disabledForeground");
        AddAlias(colors, "--color-background-elevated-secondary-opaque", "--vscode-dropdown-background");
        AddAlias(colors, "--color-background-panel", "--vscode-panel-background");
        AddAlias(colors, "--color-background-button-primary", "--vscode-button-background");
        AddAlias(colors, "--color-background-button-primary-hover", "--vscode-button-hoverBackground");
        AddAlias(colors, "--color-background-button-primary-active", "--vscode-button-hoverBackground");
        AddAlias(colors, "--color-background-button-primary-inactive", "--vscode-button-secondaryBackground");
        AddAlias(colors, "--color-background-button-secondary", "--vscode-button-secondaryBackground");
        AddAlias(colors, "--color-background-button-secondary-hover", "--vscode-button-secondaryHoverBackground");
        AddAlias(colors, "--color-background-button-secondary-active", "--vscode-list-activeSelectionBackground");
        AddAlias(colors, "--color-background-button-secondary-inactive", "--vscode-dropdown-background");
        AddAlias(colors, "--color-background-button-tertiary", "--vscode-editor-background");
        AddAlias(colors, "--color-background-button-tertiary-hover", "--vscode-list-hoverBackground");
        AddAlias(colors, "--color-background-button-tertiary-active", "--vscode-list-activeSelectionBackground");
        AddAlias(colors, "--color-text-button-primary", "--vscode-button-foreground");
        AddAlias(colors, "--color-text-button-secondary", "--vscode-button-secondaryForeground");
        AddAlias(colors, "--color-text-button-tertiary", "--vscode-descriptionForeground");
        AddAlias(colors, "--color-background-accent", "--vscode-inputValidation-infoBackground");
        AddAlias(colors, "--color-background-accent-hover", "--vscode-list-hoverBackground");
        AddAlias(colors, "--color-background-accent-active", "--vscode-list-activeSelectionBackground");
        AddAlias(colors, "--color-border-error", "--vscode-inputValidation-errorBorder");
        AddAlias(colors, "--color-border-warning", "--vscode-inputValidation-warningBorder");
        AddAlias(colors, "--color-token-input-background", "--vscode-input-background");
        AddAlias(colors, "--color-token-input-foreground", "--vscode-input-foreground");
        AddAlias(colors, "--color-token-input-placeholder-foreground", "--vscode-input-placeholderForeground");
        AddAlias(colors, "--color-token-bg-primary", "--vscode-sideBar-background");
        AddAlias(colors, "--color-token-bg-secondary", "--vscode-dropdown-background");
        AddAlias(colors, "--color-token-bg-tertiary", "--vscode-button-secondaryBackground");
        AddAlias(colors, "--color-token-bg-fog", "--vscode-editorWidget-background");
        AddAlias(colors, "--color-token-foreground", "--vscode-foreground");
        AddAlias(colors, "--color-token-description-foreground", "--vscode-descriptionForeground");
        AddAlias(colors, "--color-token-text-primary", "--vscode-foreground");
        AddAlias(colors, "--color-token-text-secondary", "--vscode-descriptionForeground");
        AddAlias(colors, "--color-token-text-tertiary", "--vscode-disabledForeground");
        AddAlias(colors, "--color-token-dropdown-background", "--vscode-dropdown-background");
        AddAlias(colors, "--color-token-border", "--vscode-panel-border");
        AddAlias(colors, "--color-token-border-default", "--vscode-panel-border");
        colors["--codex-titlebar-tint"] = "transparent";
    }

    private static void AddAlias(IDictionary<string, string> colors, string target, string source)
    {
        colors[target] = colors[source];
    }

    private static Color GetThemedColor(ThemeResourceKey key, Color fallback)
    {
        try
        {
            var color = VSColorTheme.GetThemedColor(key);
            return color.A == 0 ? fallback : Color.FromArgb(color.A, color.R, color.G, color.B);
        }
        catch
        {
            return fallback;
        }
    }

    internal static double ContrastRatio(Color first, Color second)
    {
        var firstLuminance = RelativeLuminance(first);
        var secondLuminance = RelativeLuminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05d)
            / (Math.Min(firstLuminance, secondLuminance) + 0.05d);
    }

    private static double RelativeLuminance(Color color)
    {
        double Linear(byte channel)
        {
            var value = channel / 255d;
            return value <= 0.04045d ? value / 12.92d : Math.Pow((value + 0.055d) / 1.055d, 2.4d);
        }

        return 0.2126d * Linear(color.R) + 0.7152d * Linear(color.G) + 0.0722d * Linear(color.B);
    }

    private static Color EnsureContrast(Color foreground, Color background, double ratio)
    {
        if (foreground.A < byte.MaxValue)
            foreground = Blend(background, foreground, foreground.A / 255d);
        if (ContrastRatio(foreground, background) >= ratio) return foreground;

        var black = System.Windows.Media.Colors.Black;
        var white = System.Windows.Media.Colors.White;
        var target = ContrastRatio(white, background) >= ContrastRatio(black, background) ? white : black;
        var low = 0d;
        var high = 1d;
        for (var index = 0; index < 12; index++)
        {
            var middle = (low + high) / 2d;
            if (ContrastRatio(Blend(foreground, target, middle), background) >= ratio) high = middle;
            else low = middle;
        }

        return Blend(foreground, target, high);
    }

    private static Color Blend(Color background, Color foreground, double amount)
    {
        amount = Math.Max(0d, Math.Min(1d, amount));
        return Color.FromRgb(
            (byte)Math.Round(background.R + ((foreground.R - background.R) * amount)),
            (byte)Math.Round(background.G + ((foreground.G - background.G) * amount)),
            (byte)Math.Round(background.B + ((foreground.B - background.B) * amount)));
    }

    private static string ToCss(Color color)
    {
        if (color.A == byte.MaxValue)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        return string.Format(
            CultureInfo.InvariantCulture,
            "rgba({0},{1},{2},{3:0.###})",
            color.R,
            color.G,
            color.B,
            color.A / 255d);
    }
}
