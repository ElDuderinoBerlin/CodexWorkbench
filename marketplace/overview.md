# Codex Workbench for Visual Studio

Use your local Codex CLI in Visual Studio 2022 and 2026. Codex Workbench brings docked chat, solution context, agents, approvals, and file attachments into the IDE.

- Right-click a word in the chat draft for local spelling suggestions in the selected language when the Windows dictionary is installed.
- Start an agent from **View → New Codex Agent** and choose the model and reasoning effort in the chat.
- Right-click a selection, file or project for Codex actions. Use **Alt+7** to preview an inline edit or **Alt+K** to add selected code to the chat draft.
- Hover over Codex account usage beside **Clear** for reset times and time remaining. The display refreshes every five minutes and warns you when a reported limit reaches 90%.
- Review changes in a native inline diff. Deleted lines appear in red and added lines in green. Keep, undo, or redo changes for a file or an individual change block, or use Keep All to finish reviewing all remaining files.
- Review shell changes in a Git worktree, including after stopping a turn.
- Attach images or preview a text file and add the whole file or a selection to the chat draft.

The extension uses the current Windows user's Codex sign-in or provider configuration. Install the Codex CLI locally and make Git available for shell diffs.

## Screenshots

### Codex chat

![Docked Codex chat with a completed edit and the follow-up composer](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/main/marketplace/screenshots/codex.chat.png)

### Visual Studio commands

![Visual Studio View menu with New Codex Agent and other Codex Workbench commands](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/main/marketplace/screenshots/codex.menu.png)

### Model and reasoning selection

![Codex model picker with reasoning effort and speed options](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/main/marketplace/screenshots/codex.models.png)

### Settings

![Codex settings for language, code review, the composer, and diagnostic logging](https://raw.githubusercontent.com/ElDuderinoBerlin/CodexWorkbench/main/marketplace/screenshots/codex.settings.png)

**Fork maintainer:** [Martin Martinsson](https://github.com/ElDuderinoBerlin)

**Original author:** [Rodrigo Jager](https://rodrigojager.com/) · [Original project](https://github.com/rodrigojager/codex-visual-studio-extension)

[Fork source and setup](https://github.com/ElDuderinoBerlin/CodexWorkbench) · [Releases](https://github.com/ElDuderinoBerlin/CodexWorkbench/releases)
