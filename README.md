# Codex Workbench for Visual Studio

[![Install from Visual Studio Marketplace](https://img.shields.io/badge/Visual_Studio_Marketplace-Install-5C2D91)](https://marketplace.visualstudio.com/items?itemName=MartinMartinsson.CodexWorkbench)
[![GitHub release](https://img.shields.io/github/v/release/ElDuderinoBerlin/CodexWorkbench)](https://github.com/ElDuderinoBerlin/CodexWorkbench/releases)
[![GitHub stars](https://img.shields.io/github/stars/ElDuderinoBerlin/CodexWorkbench?style=social)](https://github.com/ElDuderinoBerlin/CodexWorkbench/stargazers)

![Codex Workbench logo, a purple ribbon brain](marketplace/codex-workbench-ribbon.png)

This VSIX connects the locally installed Codex CLI to Visual Studio 2022 and 2026. It brings Codex chat, solution context, agents, and inline file comparisons into the IDE. This community fork is based on the original [Codex Community Connector](https://github.com/rodrigojager/codex-visual-studio-extension) project.

**Original author:** [Rodrigo Jager](https://rodrigojager.com/)

**Fork improvements:** [Martin Martinsson (ElDuderinoBerlin)](https://github.com/ElDuderinoBerlin)

**Copyright © 2026 Rodrigo Jager and Martin Martinsson** · [MIT License](LICENSE)

## Screenshots

| Codex chat | Settings |
| --- | --- |
| <img src="images/codex.chat.png" width="360" alt="Docked Codex chat showing a completed edit and the follow-up composer"> | <img src="images/codex.settings.png" width="360" alt="Codex settings for language, code review, the composer, and diagnostic logging"> |

| Visual Studio commands | Model and reasoning selection |
| --- | --- |
| <img src="images/codex.menu.png" width="360" alt="Visual Studio View menu with Codex Workbench, New Codex Agent, and other Codex commands"> | <img src="images/codex.models.png" width="240" alt="Codex model picker with reasoning effort and speed options"> |

### Codex Workbench in Solution Explorer

![Codex Workbench context menu in Solution Explorer with Add to Codex, Explain, Write Unit Tests, Review, Review Changes, Suggest Commit Message and Write Pull Request Description](images/codex.solution-explorer.png)

## Fork improvements

- **Chat commands (since 1.3.59).** See [Chat commands](#chat-commands) for shortcuts and examples.

- **Restore the last chat (since 1.3.57).** Codex Workbench restores the last local chat for the active solution or folder, including when you switch solutions. If the chat is missing or archived, Workbench opens the most recently updated conversation in that workspace. Clearing the chat or opening a workspace with no history opens a fresh draft.

- **Editor and Solution Explorer actions (since 1.3.53).** Right-click a file, folder, project or solution and open **Codex Workbench**. Choose **Add to Codex**, **Explain**, **Write Unit Tests**, **Review**, **Review Changes**, **Suggest Commit Message** or **Write Pull Request Description**. The same menu is available in the code editor. Each action appends an editable draft to the chat for you to send.

- **Inline editing (since 1.3.53).** Select up to 6,000 characters in the editor or place the caret on a non-empty line. Press **Alt+7** or choose **Edit with Codex Inline**. Enter an instruction, preview the proposed replacement and choose **Apply** to insert it. The preview uses the configured default model through the built-in OpenAI provider. **Alt+K** adds the selected code to the chat draft.

- **[Account usage and limit warnings](#account-usage-and-limit-warnings) (since 1.3.51).** See how much of your Codex allowance you’ve used beside **Clear**. A warning above the composer tells you when a limit is close and when it resets.

- **Keep All in native reviews (since 1.3.48).** Keep the current file and move on to the next remaining file, or choose **Keep All** to finish the entire comparison while preserving the current workspace contents, including previously undone changes.

- **Folder references (since 1.3.47).** Drag physical or virtual folders from Solution Explorer, or directories from Windows Explorer, into the chat to insert their names as text. For example, dragging the `Views` folder inserts `Views` into the current draft. Folder contents are left in place.

- **Project and solution references (since 1.3.46).** Drag project or solution roots into the composer to insert their names. Visual Studio project references that offer only Move or Link are accepted safely, and the original project structure is preserved.

- **Native file and image drag and drop (since 1.3.34, improved in 1.3.42).** Drag multiple files or images from Windows Explorer or Solution Explorer. File attachments and image previews can be removed individually before sending. Drop targets follow the native WebView2 and its Chromium child windows, and no Shift key is required.

- **Assistant image previews (since 1.3.45).** Display local screenshots and generated images directly in the conversation. Windows drive paths, file URLs, Unicode filenames and escaped paths are supported. Images from earlier responses remain viewable while their source files are available.

- **Long pasted text.** The composer shows large pastes as removable text attachments. Click one to preview it. The full text travels in the message, including queued follow-ups, without requiring a file on disk.

- **Progress during long tasks.** The chat folds earlier steps as Codex works. Expand the work section to review them. The current update and its tools stay visible. In the classic WPF fallback, each update replaces the previous status and the final reply appears separately.

- **Clear draft (since 1.3.43).** Use the localized **Clear** button beside the attachment button to remove the current draft text, images, files and other attached context in one action. Submitted messages and queued follow-ups are preserved.

- **Persistent chat zoom (since 1.3.42).** The selected zoom level is saved per Windows user and restored after restarting Visual Studio or opening another chat window.

- **Sharper chat text (since 1.3.40).** The native windowed WebView2 renders text directly with subpixel antialiasing at high DPI. The chat uses the Visual Studio environment font family and size with normal font weight, matching the IDE typography more closely.

- **Responsive chat viewport (improved in 1.3.39).** The conversation scrolls vertically without an unnecessary horizontal scrollbar. Individual code blocks retain their own horizontal scrolling.

- **Word selection in the composer (since 1.3.37).** Double-click selects a word and triple-click selects a paragraph.

- **Improved theme handling (since 1.3.33).** Adapts the chat palette to built-in Light and Dark themes and third-party Visual Studio themes. Codex Workbench uses the active IDE color resources for chat surfaces, text, buttons, inputs, menus, tooltips, and selection, with automatic updates when the theme changes and contrast correction for low-contrast text.

- **Automatic follow-up queue.** In Queue mode (the default), pending messages are submitted sequentially after the current turn finishes, even when it finishes without an assistant text response. Steer remains available for immediate input during a running turn.

- **Contextual follow-up suggestions.** Suggest a specific next action, a comparison of options, or an investigation of a reported failure. Accept with **Tab** and edit it before sending. The selected Codex model can generate a context-aware suggestion. Suggestions follow the conversation language independently of the Visual Studio interface language, with a localized alternative if the generated suggestion is clearly in a different language. Since 1.3.50, automatically generated attachment headings are excluded from language detection.

- **Clickable file references.** Open file links from chat directly in the Visual Studio editor, including conversation-relative paths and line/column positions.
- **Context usage.** Hover over or focus the context indicator next to the model selector to see live context window statistics.
- **Optional multilingual tooltips.** Explanations for composer features, reasoning effort, follow-up actions, and classic interface controls can be enabled or disabled in Settings. Available in English, German, French, Spanish, and Portuguese.
- **Native inline diff.** Deleted lines appear in red and added lines in green. For shell changes in a Git worktree, the host compares file contents before and after the Codex turn, including when the app server confirms that **Stop** interrupted it. **Keep** preserves the current contents and advances to the next file. **Keep All** finishes the review. **Undo** reverses the displayed patch for the selected file. **Redo** reapplies it in the same view. Existing local edits are included in the baseline.
- **Review individual blocks.** When a file has several separate changes, choose a block by line number and use **Keep**, **Undo**, or **Redo** for that block. Undo and Redo verify the block at its expected location before applying it.
- **Attach text with a preview.** Choose **View → Attach Text File to Codex** for TXT, LOG, Markdown, JSON, or CSV. Review up to the first 128 Ki characters and add the whole file or a selection of up to 16 Ki characters to the current chat draft. The content is sent when you submit the draft.
- **Shared background process.** Compatible Visual Studio instances can use one Codex App Server. Each window has its own connection and can start or interrupt requests independently. See [Architecture](#architecture) for the setting and fallback behavior.
- **Runtime diagnostics.** Open **View → Codex Runtime Diagnostics** to see the VSIX and worker versions, the active worker PID, the CLI path, and the most recent startup failure.
- **Less work for large changes.** The diff viewer loads the selected file on demand and coalesces live updates. Git review search fetches patches for multiple files in a single call. The `@` search retains only the best 30 matches as it scans.
- **More responsive chat.** Local history loads in batches. Identical WebView settings leave the settings file untouched. The classic image picker prepares attachments in the background and reuses their data if the files remain unchanged before sending.

Performance measurements, verification steps, and the status of manual testing in the regular Visual Studio instance are documented in the [code review](CODE-REVIEW.md) and [architecture plan](PLAN.md). See the [changelog](CHANGELOG.md) for the release history.

## Spelling suggestions

Right-click a word in the chat draft and choose a correction. Codex Workbench uses the Windows spelling dictionary for the selected interface language when installed. The browser menu remains available for other languages. Corrections are local and can be undone with **Ctrl+Z**.

## Chat commands

In **Settings → General → Editor → Enter key**, choose **Send** (default) or **New line**. **Ctrl+Enter** sends in either mode and **Shift+Enter** inserts a line break. The previous multiline setting maps to **New line** to avoid accidental sends.

Type one command in the chat input and send it with the arrow button or your configured shortcut. Keep the command on one line. For example, type `/clear` on its own to start a fresh chat, even if a file is attached.

| Command | What it does |
| --- | --- |
| `/help` | Show the command list. |
| `/clear`, `/new`, `/reset` | Start a new chat with an empty context. The previous chat stays in the history. |
| `/history` | Search and reopen chats for the active solution or folder. |
| `/rename Fix invoice totals` | Rename the current chat to **Fix invoice totals**. |
| `/compact` | Summarize the current conversation to free up context for follow-up questions. |
| `/stop` | Interrupt the current response. |
| `/settings` | Open Workbench settings. |
| `/model` | Choose a model and reasoning effort from the built-in Codex menu. |
| `/status` | View the current Codex session status in the built-in menu. |

After `/clear`, reopening the solution starts with a fresh draft until you send a message or reopen a chat from `/history`. To clear the input and attachments in the current chat, use the **Clear** button.

For `/model` or `/status`, type `/` and choose the command from the Codex menu. Model and reasoning changes apply to the next request. Workbench saves the selection across Visual Studio restarts.

## Architecture

**Settings → General → Visual Studio → Share background process across Visual Studio instances** is on by default. Turn it off and restart Visual Studio to use a dedicated worker in each instance. Restart any other open instances to apply the change there too. You can set this separately in Codex Workbench and Claude Workbench.

```mermaid
flowchart LR
    A["Visual Studio A · WebView2 and VSIX"]
    B["Visual Studio B · WebView2 and VSIX"]
    subgraph Budget["Shared CPU budget · 30% by default"]
        Worker["CodexGitWorker.exe · shared .NET 11 worker"]
        Server
        Suggestion
    end
    A <-->|Named pipe A| Worker
    B <-->|Named pipe B| Worker
    Server["Codex CLI · app-server"]
    Worker <-->|Authenticated loopback WebSockets| Server
    Worker --> Suggestion["Isolated Codex CLI suggestion"]
    Server --> Queue["MSBuild queue · shared with Claude"]
    Queue --> Builds["1 build · 2 compilation slots by default"]
    A --> Snapshot["Temporary Git snapshot worker"]
```

Minimizing a Visual Studio window pauses drawing in its chat WebView. The worker keeps processing the request. Restoring the window shows the latest state without resending the message.

Each Visual Studio process keeps its own editor context, chat view, approval dialogs and native diff view. The first compatible instance starts a self-contained .NET 11 worker on Windows x64. Each instance connects over a separate named pipe restricted to the current Windows user. Different Windows sessions, elevation levels, installation paths and CLI environments can result in separate workers.

### Codex App Server

The worker shares one Codex App Server across connections with matching CLI, profile, arguments and environment settings. The server listens on a dynamically assigned loopback port and authenticates each WebSocket with a random token. Each pipe has its own WebSocket, JSON-RPC request IDs and approval routing. The worker filters chat lifecycle events by thread so starting a chat in one solution does not open it in another. If the CLI cannot start an authenticated listener, the extension falls back to a dedicated server over standard streams before sending the request.

The worker makes one scheduled usage request every five minutes and distributes the result to connected windows. AI follow-up suggestions run in isolated, read-only CLI invocations. Git comparisons still use separate short-lived workers with a temporary index and object store.

### Performance and resources

Open **Settings → General → Performance and resources** in either Workbench. Both extensions read the same preferences for your Windows account. The monitor can be switched on or off immediately. Restart all Visual Studio instances after changing resource limits so every worker starts with the new policy. Existing saved limits take precedence over the defaults.

| Setting | Default | Effect |
| --- | --- | --- |
| Limit background work | On | Turn this off to disable all Workbench resource limits. Your saved values are retained. |
| CPU limit | **30%** | Choose 1–100% of CPU capacity for the worker group. |
| Share the CPU limit across workers | On | Codex and Claude share one budget across Visual Studio instances. Turn it off to give each worker its own budget. |
| Use below-normal priority | On | Give interactive applications priority over background work. |
| Shared build queue | On | Coordinate Workbench builds across Codex, Claude and all Visual Studio instances for this Windows account. |
| Concurrent build requests | 1 | Choose 1–16 build invocations. Each solution build uses one place, even with multiple MSBuild nodes. |
| Parallel build workers | 2 | Choose 1–64. Limits the default .NET processor count and concurrent MSBuild compilation slots. |
| Concurrent UI test runs | 1 | Choose 1–16 simultaneous GUI test runs. |
| Share the UI test limit across solutions | On | Both add-ins share this limit across solutions and Visual Studio instances in the same Windows session. Turn it off for separate limits per solution. |
| Show resource usage in chat | On | Refresh the diagnostic strip every five seconds while visible. This setting also works with resource limits disabled. |

**Scope.** The worker and its CLI descendants join a Windows job object. Visual Studio, its WebView and builds you start from the IDE remain outside the group. Sharing the CPU limit works even with separate background processes. Each shared worker has its own cleanup job so stopping one leaves the others running. Windows sessions and elevation levels have separate budgets. If a parent job prevents joining the group, the worker tries a private limit. Windows restrictions can also prevent that fallback.

**Build queue.** If Codex and Claude start builds at the same time, the first invocation to reach a supported MSBuild target gets the next available place. Other builds wait in arrival order. Stopping a build releases its place. The queue applies to the build phase. A waiting command can already have a `dotnet.exe` process. Restore-only commands, `--no-build` test runs and projects that skip the imported targets do not join the queue.

**Reading the diagnostic strip.** *Builds* and *Queued* count running and waiting requests in this queue. *.NET hosts* counts recognized build, compiler and test hosts in the Workbench worker groups. CPU measures the workers and their child processes as a percentage of the whole machine. The CPU percentage appears after the second sample. RAM sums their working sets, including shared pages. Unrelated .NET processes are excluded. *UI tests* shows active and waiting shared test runs while any are present. A test without a build can run while *Builds* shows zero.

**Builds and tests.** Each worker has a compiler server of its own, which its child builds reuse. Builds from Visual Studio or a terminal never share it. MSBuild nodes are not reused. The worker supplies `Workbench.Resources.targets` with its compiled tasks through the child environment, preserving any explicit `CustomAfterMicrosoftCommonTargets` override. The extra slots apply to MSBuild projects that load those targets. The worker limits explicit MSBuild node counts such as `dotnet build -m:10` to **Parallel build workers** for supported commands found on its child `PATH`. Smaller counts stay unchanged. With one build request at a time, MSBuild schedules the projects within that budget. An admitted sub-build launched through a shell can reuse its parent’s place. Multiple concurrent requests and larger node pools still use compilation slots for changed projects. Those slots allow a compilation to proceed after five minutes. If a sandbox prevents access to the queue or the slots, the build continues without them. A queued build waits until admitted or cancelled. `dotnet test` keeps its place in the build queue until the tests have finished.

**GUI tests.** By default, one WinForms or WPF test project runs at a time across both add-ins. This includes `dotnet test --no-build` on SDKs with `VsTestUseMSBuildOutput`. Projects can opt in with `WorkbenchUiTests=true`. Shared runs wait until a slot is free or the command is cancelled. The test framework still controls parallelism within a run. With sharing off, project tests use the nearest solution directory and can proceed after an hour of waiting. Direct test commands then run independently.

The worker adds a `dotnet` launcher to its child `PATH` for build limits. With test sharing on, it also adds a `vstest.console.exe` launcher when that command is available. Direct `dotnet vstest`, `dotnet test <assembly.dll>` and `vstest.console.exe` commands share the same slots for assemblies that reference Windows Desktop in their runtime configuration or have no such configuration file. A direct command uses one slot even when given multiple assemblies. Absolute executable paths, shells that replace `PATH`, standalone test executables and other runners can bypass this check. Visual Studio and independent terminals keep their original `PATH`. Restart all Workbench instances after updating both extensions.

After a Release build, run these checks with PowerShell 7.4 or newer on Windows. The solution test uses the sibling Workbench checkout when available.

```powershell
./scripts/Test-ResourceSettings.ps1
./scripts/Test-ResourceLimits.ps1
./scripts/Test-ResourceSlots.ps1
./scripts/Test-GuiTestLimit.ps1
./scripts/Test-BuildQueue.ps1
./scripts/Test-QueuedSolutions.ps1
./scripts/Test-NestedBuild.ps1
./scripts/Test-ResourceMonitor.ps1
```

### Lifetime and recovery

Closing one instance disconnects its pipe. The worker interrupts requests that this instance had started, including one that Codex accepted after the window was gone. Other windows can continue working. If Codex does not confirm the interruption within five seconds and no other window uses the server, the worker ends it. The worker exits 60 seconds after the last client disconnects. If the worker exits unexpectedly, the next request reconnects. Interrupted requests are never resubmitted automatically. To verify sharing, open **View → Codex Runtime Diagnostics** in two instances and compare their worker process IDs.

The VSSDK host manages the WebView, editor context, native diff view, and approval dialogs. The VSIX ships a self-contained worker for Windows x64 with its own .NET 11 runtime. The local Codex CLI controls runtime version, sign-in, and provider configuration. [Microsoft Learn on Visual Studio extensibility models](https://learn.microsoft.com/en-us/visualstudio/extensibility/visualstudio-extensibility/how-it-works/models/extensibility-models?view=visualstudio)

The chat uses a windowed WebView2 and the Visual Studio environment font. The windowed browser registers its native window and Chromium child windows as OLE drop targets for Windows Explorer files and Solution Explorer project item references, including when Chromium recreates its windows. The composition control remains available for recovery if the windowed host fails to start.

## Account usage and limit warnings

Codex Workbench refreshes account limits every five minutes while the app server is running and also applies live updates from the server. The percentage beside **Clear** shows the highest usage across the limits reported by your local Codex app server. For example, if you’ve used **92%** of your five-hour allowance and **36%** of your weekly allowance, the composer shows **92%** and warns you about the five-hour limit.

- **Hover over the percentage** or focus it with the keyboard to see usage, local reset times and time remaining for each window.
- **Open the overview** by clicking the percentage or **View usage** in the warning. Each available time window has its own progress bar, local reset time and time remaining until reset. Some accounts report just one window.
- **Dismiss the warning** with **×**. It appears at **90%** for each window. If you reach **100%**, a separate notice appears even if you dismissed the earlier warning.
- **Check for updates** with **Refresh** in the overview. Codex Workbench also listens for account updates and requests fresh values after a reset.
- **If the percentage is missing**, click **Usage** beside **Clear** to open the overview and retry. Since 1.3.52, this button stays available while Codex is loading limits or has no current data.

## Installation and usage

1. Use Visual Studio 2022 or 2026 for x64 with the Core Editor. The classic extension host requires .NET Framework 4.7.2 or newer.
2. Install the Codex CLI locally and run `codex --version` to confirm it is available. Sign in with `codex login` or configure your provider locally. Shell diffs require `git`.
3. Install Codex Workbench from the [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=MartinMartinsson.CodexWorkbench), or download the `.vsix` from [GitHub Releases](https://github.com/ElDuderinoBerlin/CodexWorkbench/releases) for manual installation. The [publishing guide](VEROEFFENTLICHUNG.md) explains how to launch the VSIX Installer directly if opening the package brings up a console window.
4. Open **View → Codex Workbench** in Visual Studio. Drag project, solution and folder names into the composer to refer to them in your prompt. Drop individual files or images to attach them, use `@` to find files, or attach images using the file picker or clipboard.
5. To start a new agent, choose **View → New Codex Agent**.

### Theme handling

- Select your preferred theme in Visual Studio. Codex Workbench automatically adopts the active theme, including custom color palettes.
- Chat windows update immediately when the IDE theme changes. The WebView uses the same theme colors for the composer, controls, menus, tooltips, and selection highlights.
- Text contrast is corrected automatically when the selected theme provides hard-to-read foreground and background combinations.

### Tooltips and context information

- **Show tooltips** is enabled by default. To change it, open **Settings → General → Visual Studio → Show tooltips**. The preference is saved and applies to the modern chat and classic interface.
- Hover over options such as **Include IDE context**, **Plan mode**, **Pursue goal**, or **Plugins** to learn what they do. Reasoning effort and Queue/Steer controls also provide explanations.
- Hover over the small circular context indicator beside the model selector to see the percentage of context used, the number of tokens used, and the model's total context window when reported by Codex. Keyboard users can focus the indicator as well.
- The context information remains available when general tooltips are disabled. Until the runtime reports usage, the indicator displays that context usage is unavailable.

### Follow-up suggestions

- Suggestions appear in the empty composer. If no useful follow-up is available, the normal placeholder stays visible. Press **Tab** to insert the proposed text, or start typing to enter your own message.
- AI suggestions use the latest exchange, short excerpts of up to two earlier exchanges, and the selected Codex model in an ephemeral, read-only CLI invocation. Local suggestions remain available immediately and serve as the fallback when the model is unavailable or a custom provider or profile is active. The AI request uses the built-in Codex provider and existing CLI authentication.
- **Settings → General → Visual Studio → Use AI for follow-up suggestions** is enabled by default and can be disabled to avoid additional model requests. Suggestions support English, German, French, Spanish, and Portuguese.
- **Settings → General → Visual Studio → Show follow-up suggestions** controls visibility. It is enabled by default and the preference is saved.

The fork has its own VSIX identity as of 1.3.12. Visual Studio lists it as a new extension. If you have 1.3.11 or an earlier build under the original identity, disable that entry before switching to the fork.

The extension uses the current Windows user's sign-in and provider configuration. Extension settings are stored under `%LOCALAPPDATA%\CodexVsix`, and sessions are stored in the user's Codex home directory. Optional diagnostic logging is disabled by default.

## Building and publishing

The build requires Visual Studio MSBuild with VSSDK, Node.js, and the .NET SDK specified in [global.json](global.json). Run these commands from the repository root in Developer PowerShell for Visual Studio.

```powershell
dotnet restore CodexVs2026Extension.sln --locked-mode
dotnet test CodexVs2026Extension.sln -c Release --no-restore -p:BuildVsixPackage=false
node --test scripts/tests/webview-compatibility.test.mjs
node scripts/Test-WebViewHistoryGuard.cjs
msbuild CodexVsix/CodexVsix.csproj /t:Rebuild /m:1 /p:Configuration=Release /p:BuildVsixPackage=true
./scripts/Test-VsixPackage.ps1 -VsixPath CodexVsix/CodexVsix.vsix -TestGitWorker -TestAppServerWorker
```

After a Release build of the solution, run `node --test scripts/tests/shared-worker.test.mjs`. It starts the built worker with a simulated CLI and checks interruption, late replies, unresponsive servers and isolation between windows. CI runs the same test.

Some files are copies shared with Claude Workbench. `node scripts/Test-SharedSources.mjs` reports copies that changed on one side only. Check out both repositories side by side, apply the change to both and run the script with `--update`.

The shared server uses the WebSocket transport of the Codex CLI, which OpenAI describes as [experimental and unsupported](https://learn.chatgpt.com/docs/app-server.md). Check the fallback after a CLI update by comparing the worker process IDs with sharing turned on and off.

After a solution build, run `pwsh -NoProfile -File ./scripts/Test-SharedWorker.ps1 -Configuration Release` in PowerShell 7.4 or newer with a WebSocket-capable Codex CLI on PATH. The test runs two clients in both modes, checks their process IDs and verifies that the surviving client still receives responses when its peer disconnects. It also starts two ephemeral threads in a temporary Codex home and checks that each client receives only its own start notification. The test sends no model prompt.

The [push workflow](.github/workflows/vsix-push-release.yml) builds and verifies the VSIX on each branch push, then attaches it to a GitHub prerelease. The [publishing checklist](VEROEFFENTLICHUNG.md) covers versioning, signing, and uploading to the Visual Studio Marketplace.

## License and credits

The source code is available under the [MIT License](LICENSE). See the [contributors](CONTRIBUTORS.md), the [bundled WebView source notes](CodexVsix/UI/CodexWebview/SOURCE.md), and the [third-party notices](THIRD-PARTY-NOTICES.md) for further credits. The .NET runtime license and notices ship alongside the worker in the VSIX.
