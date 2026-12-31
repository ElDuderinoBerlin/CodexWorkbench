# Codex webview bundle

This directory contains the frozen official Codex webview bundle used by the
CyberVinci/Theia port at:

`C:\Users\Rodrigo\Desktop\CyberVinci\Modificacoes\Codex\packages\codex\resources`

The synchronized host target identifies the upstream UI as
`OpenAI.chatgpt` `26.5527.31454`. The Visual Studio host injects its own
WebView2 transport, IDE theme variables, locale, and app-server bridge at
runtime; the bundled UI assets retain the upstream rendering structure. The
Visual Studio host applies the active palette to both the root and nested
Codex theme scopes, including after a live theme change.

`codex-visual-studio-history-guard.js` is owned by this Visual Studio host and
is intentionally not copied from the CyberVinci source. It adds bounded
history controls and browser-native lazy rendering without changing the
frozen official bundle or its synchronized shim.

`codex-visual-studio-diagnostics.js` is also host-owned. It contributes the
opt-in diagnostics switch to the official settings surface while preserving
the frozen upstream bundle. It also provides localized switches for tooltips
and follow-up suggestions. Detailed browser logging remains disabled until
that setting is explicitly enabled.

The bundled composer forwards dropped file objects to the Visual Studio host
through WebView2 and uses the existing localized drop-to-attach hint without
a keyboard modifier.

The bundled composer and add-context menu also contain localized explanatory
tooltips, covered by the WebView compatibility tests.

The bundled text editor uses the browser's mouse click count when available.
This keeps a double-click on the native word-selection path and reserves
paragraph selection for a triple-click.

The composer uses the host-owned `codex-workbench-follow-up-suggestions.js`
module to derive editable follow-up drafts from completed local turns and
request an optional AI-generated alternative from the host. The
WebView compatibility tests cover the suggestion selection and Tab acceptance.

The local conversation view calls `codex-workbench-progress.js` to group
earlier steps during a running turn. This changes only the presentation.
The app server's message phases and stored conversation stay intact.

Run `scripts/Sync-CyberVinciCodexWebview.ps1` to refresh this frozen copy from
the local CyberVinci source.
