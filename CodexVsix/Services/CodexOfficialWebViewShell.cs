using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace CodexVsix.Services;

internal static class CodexOfficialWebViewShell
{
    internal const string OfficialExtensionVersion = "26.5527.31454";
    // Keep the shell origin (and its persisted state) stable, but give each VSIX
    // version a fresh origin for the frozen, fixed-name asset chunks.
    internal static readonly string AssetHostName = "codex-assets-v" + ExtensionInfo.Version.Replace('.', '-') + ".local";
    internal const string ShellHostName = "codex-shell.local";

    private static readonly Regex RelativeAssetRegex = new(
        "\\b(src|href)=([\"'])\\./([^\"']+)\\2",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Keep the activity ring outside the stop button and the attachment list scrollable.
    private const string ComposerStyles = """
        <style>
        #root button[data-workbench-running] {
            position: relative;
        }
        #root button[data-workbench-running]::after {
            content: "";
            position: absolute;
            inset: -2.5px;
            border: 1px solid #b4bbc5;
            border-radius: 50%;
            pointer-events: none;
            opacity: 0.34;
        }
        @media (prefers-reduced-motion: no-preference) {
            #root button[data-workbench-running]::after {
                animation: workbench-stop-pulse 3s ease-in-out infinite;
            }
        }
        @keyframes workbench-stop-pulse {
            0%, 100% { opacity: 0.08; }
            50% { opacity: 0.58; }
        }
        /* Keep progress legible without repainting at the monitor refresh rate. */
        #root .loading-shimmer-pure-text, #root .loading-shimmer {
            animation-timing-function: steps(24, end);
        }
        #root [data-composer-attachments-row] {
            overflow-x: hidden;
            overflow-y: auto;
            max-height: min(9rem, 30vh);
            scrollbar-width: thin;
            scroll-padding-block: 4px;
        }
        #root [data-composer-attachments-row]::-webkit-scrollbar {
            display: block;
            width: 8px;
        }
        #root [data-composer-attachments-row]::-webkit-scrollbar-thumb {
            background: var(--vscode-scrollbarSlider-background, #8888);
            border-radius: 4px;
        }
        #root [data-composer-attachments-row] > div {
            min-width: 0;
            flex-wrap: wrap;
            align-items: center;
            gap: 6px;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] {
            max-width: min(100%, 16rem);
            min-width: 0;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] > span {
            padding: 4px 32px 4px 6px;
            gap: 6px;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] > span > span:first-child {
            width: 24px;
            height: 24px;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] > span > span:nth-child(2) > span:nth-child(2) {
            display: none;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] .truncate {
            max-width: none;
        }
        #root [data-composer-attachments-row] [class~='group/file-attachment'] > button:last-child {
            width: 22px;
            height: 22px;
            right: 5px;
            top: 50%;
            transform: translateY(-50%);
        }
        </style>
        """;

    private const string WebView2TransportAdapter = @"
<script>
(function () {
  'use strict';
  if (!window.chrome || !window.chrome.webview) {
    return;
  }
  window.chrome.webview.addEventListener('message', function (event) {
    if (event.data && event.data.type === 'vs-file-drop-hint') {
      if (event.data.text) document.body.setAttribute('data-vs-file-drop', event.data.text);
      else document.body.removeAttribute('data-vs-file-drop');
      return;
    }
    window.dispatchEvent(new MessageEvent('message', {
      data: event.data,
      origin: window.location.origin,
      source: window
    }));
  });
})();
</script>";

    private const string ThemeAdapter = @"
<script>
(function () {
  'use strict';
  function applyVariant(variant) {
    var root = document.documentElement;
    root.style.colorScheme = variant;
    root.classList.toggle('light', variant === 'light');
    root.classList.toggle('dark', variant === 'dark');
    if (document.body) {
      document.body.classList.toggle('light', variant === 'light');
      document.body.classList.toggle('dark', variant === 'dark');
    }
  }
  function apply(theme) {
    if (!theme || typeof theme !== 'object') return;
    var root = document.documentElement;
    var colors = theme.colors || {};
    var palette = document.getElementById('codex-vs-theme-palette');
    var paletteStyle = palette && palette.sheet && palette.sheet.cssRules[0] && palette.sheet.cssRules[0].style;
    Object.keys(colors).forEach(function (name) {
      if (/^--[A-Za-z0-9_.-]+$/.test(name) && typeof colors[name] === 'string') {
        root.style.setProperty(name, colors[name], 'important');
        if (paletteStyle) paletteStyle.setProperty(name, colors[name], 'important');
      }
    });
    var variant = theme.variant === 'light' ? 'light' : 'dark';
    if (paletteStyle) paletteStyle.setProperty('color-scheme', variant, 'important');
    applyVariant(variant);
  }
  var initialVariant = document.querySelector('meta[name=""codex-theme-variant""]');
  if (initialVariant) applyVariant(initialVariant.getAttribute('content') === 'light' ? 'light' : 'dark');
  window.addEventListener('message', function (event) {
    var data = event.data;
    if (data && data.type === 'theme-updated') {
      apply(data.theme || data);
    }
  });
})();
</script>";

    public static string Build(
        string resourceRoot,
        string webviewId,
        string locale,
        CodexVisualStudioTheme theme,
        string? initialRoute = null,
        bool diagnosticLoggingEnabled = false,
        bool tooltipsEnabled = true,
        bool followUpSuggestionsEnabled = true,
        bool aiFollowUpSuggestionsEnabled = true)
    {
        var indexPath = Path.Combine(resourceRoot, "webview", "index.html");
        var shimPath = Path.Combine(resourceRoot, "codex-acquire-vscode-api-shim.js");
        var historyGuardPath = Path.Combine(resourceRoot, "codex-visual-studio-history-guard.js");
        var diagnosticsPath = Path.Combine(resourceRoot, "codex-visual-studio-diagnostics.js");
        if (!File.Exists(indexPath)
            || !File.Exists(shimPath)
            || !File.Exists(historyGuardPath)
            || !File.Exists(diagnosticsPath))
        {
            var missingPath = !File.Exists(indexPath)
                ? indexPath
                : !File.Exists(shimPath)
                    ? shimPath
                    : !File.Exists(historyGuardPath)
                        ? historyGuardPath
                        : diagnosticsPath;
            throw new FileNotFoundException("The bundled Codex webview is incomplete.", missingPath);
        }

        var html = File.ReadAllText(indexPath)
            .Replace("<!-- PROD_BASE_TAG_HERE -->", string.Empty)
            .Replace("<!-- PROD_CSP_TAG_HERE -->", string.Empty);
        html = Regex.Replace(html, "<base\\b[^>]*>", string.Empty, RegexOptions.IgnoreCase);
        html = RelativeAssetRegex.Replace(
            html,
            match => string.Format(
                "{0}={1}https://{2}/webview/{3}{1}",
                match.Groups[1].Value,
                match.Groups[2].Value,
                AssetHostName,
                match.Groups[3].Value));
        html = AppendWebviewIdToModuleEntrypoint(html, webviewId);
        html = Regex.Replace(
            html,
            "<html\\s+lang=([\"'])[^\"']*\\1",
            "<html lang=\"" + WebUtility.HtmlEncode(NormalizeLocale(locale)) + "\"",
            RegexOptions.IgnoreCase);

        var meta = "<meta name=\"codex-version\" content=\"" + OfficialExtensionVersion + "\">\n"
            + "<meta name=\"codex-session-id\" content=\"vs-" + WebUtility.HtmlEncode(webviewId) + "\">\n"
            + "<meta name=\"codex-build-flavor\" content=\"prod\">\n"
            + "<meta name=\"codex-view-kind\" content=\"sidebar\">\n"
            + "<meta name=\"codex-theme-variant\" content=\"" + theme.Variant + "\">\n"
            + "<meta name=\"codex-diagnostic-logging-enabled\" content=\""
            + (diagnosticLoggingEnabled ? "true" : "false")
            + "\">\n"
            + "<meta name=\"codex-tooltips-enabled\" content=\""
            + (tooltipsEnabled ? "true" : "false")
            + "\">\n"
            + "<meta name=\"codex-follow-up-suggestions-enabled\" content=\""
            + (followUpSuggestionsEnabled ? "true" : "false")
            + "\">\n"
            + "<meta name=\"codex-ai-follow-up-suggestions-enabled\" content=\""
            + (aiFollowUpSuggestionsEnabled ? "true" : "false")
            + "\">\n"
            + "<meta name=\"initial-route\" content=\"" + WebUtility.HtmlEncode(NormalizeRoute(initialRoute)) + "\">";
        html = Regex.Replace(
            html,
            "(<meta\\s+name=([\"'])viewport\\2[^>]*>)",
            "$1\n" + meta,
            RegexOptions.IgnoreCase);

        var shim = AdaptShimForWebView2(File.ReadAllText(shimPath));
        var historyGuard = File.ReadAllText(historyGuardPath);
        var diagnostics = File.ReadAllText(diagnosticsPath);
        var labels = new LocalizationService(locale);
        var actions = labels.CreateComposerEnterBehaviorOptions();
        var enterText = Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            sendKey = labels.ComposerEnterBehaviorLabel,
            enterHint = labels.ComposerEnterHint,
            enter = actions[0].Label,
            ctrlEnter = actions[1].Label
        }, new Newtonsoft.Json.JsonSerializerSettings { StringEscapeHandling = Newtonsoft.Json.StringEscapeHandling.EscapeHtml });
        var injection = "<style id=\"codex-vs-viewport\">html,body,#root{max-width:100%;min-width:0;overflow-x:clip!important;}"
            + "#root [role=main]{max-width:100%;min-width:0;overflow-x:hidden;}"
            + "#root .thread-scroll-container{max-width:100%;min-width:0;overflow-x:hidden!important;}"
            + "body[data-vs-file-drop]::after{content:attr(data-vs-file-drop);pointer-events:none;position:fixed;"
            + "inset:0;display:grid;place-items:center;z-index:2147483647;border:2px solid var(--vscode-focusBorder);"
            + "color:var(--vscode-foreground);background:color-mix(in srgb,var(--vscode-sideBar-background) 85%,transparent);}</style>\n"
            + "<style id=\"codex-vs-theme-palette\">" + theme.ToCss() + "</style>\n"
            + ComposerStyles + "\n"
            + ThemeAdapter + "\n"
            + WebView2TransportAdapter + "\n"
            + "<script>window.codexEnterText=" + enterText + ";</script>\n"
            + "<script>" + shim + "</script>\n"
            + "<script>" + historyGuard + "</script>\n"
            + "<script>" + File.ReadAllText(Path.Combine(resourceRoot, "workbench-commands.js")) + "</script>\n"
            + "<script>" + File.ReadAllText(Path.Combine(resourceRoot, "workbench-resources.js")) + "</script>\n"
            + "<script>" + File.ReadAllText(Path.Combine(resourceRoot, "workbench-spelling.js")) + "</script>\n"
            + "<script>" + File.ReadAllText(Path.Combine(resourceRoot, "workbench-paste.js")) + "</script>\n"
            + "<script>" + diagnostics + "</script>\n";
        html = Regex.Replace(
            html,
            "(<script\\b(?=[^>]*\\btype=([\"'])module\\2)[^>]*>)",
            injection + "$1",
            RegexOptions.IgnoreCase);
        return html;
    }

    internal static string AdaptShimForWebView2(string shim)
    {
        const string parentTransport = "window.parent.postMessage({ channel: CHANNEL, webviewId: webviewId, message: message }, '*');";
        const string nativeTransport = "window.chrome.webview.postMessage({ channel: CHANNEL, webviewId: webviewId, message: message });";
        if (shim.IndexOf(parentTransport, StringComparison.Ordinal) < 0)
        {
            throw new InvalidDataException("The bundled Codex VS Code API shim has an unexpected transport shape.");
        }

        return shim.Replace(parentTransport, nativeTransport);
    }

    private static string AppendWebviewIdToModuleEntrypoint(string html, string webviewId)
    {
        return Regex.Replace(
            html,
            "(<script\\b(?=[^>]*\\btype=([\"'])module\\2)(?=[^>]*\\bsrc=)[^>]*\\bsrc=([\"']))([^\"']+)(\\3)",
            match =>
            {
                var src = match.Groups[4].Value;
                var separator = src.IndexOf('?') >= 0 ? "&" : "?";
                return match.Groups[1].Value
                    + src
                    + separator
                    + "webviewId="
                    + Uri.EscapeDataString(webviewId)
                    + match.Groups[5].Value;
            },
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1));
    }

    private static string NormalizeLocale(string locale)
    {
        return string.IsNullOrWhiteSpace(locale) ? "en-US" : locale.Trim();
    }

    private static string NormalizeRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return "/";
        }

        return route![0] == '/' ? route : "/" + route;
    }
}
