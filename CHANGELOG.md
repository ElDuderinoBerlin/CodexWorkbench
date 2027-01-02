# Changelog

## 1.3.84 - 2027-01-02

- Show a subtle three-second pulse around the stop button and keep it still when reduced motion is enabled.

## 1.3.83 - 2026-12-31

- Prevent nested builds from waiting for their parent and respect the worker limit for explicit MSBuild node counts.

## 1.3.82 - 2026-12-31

- Share one configurable GUI test limit across solutions and both Workbenches, including direct dotnet vstest runs.

## 1.3.81 - 2026-12-31

- Speed up builds started by Codex with a separate compiler server and precompiled queue tasks. The CPU budget, build queue and slots still apply.
- Release the build or test slot of a failed project at once. Later projects no longer wait five minutes and fail.
- Continue a build without the queue or a slot if a sandbox prevents access to their files.
- Skip the build slot for projects without changes.

## 1.3.80 - 2026-12-31

- Document the shared build queue, diagnostic strip and resource settings.

## 1.3.79 - 2026-12-31

- Show live Workbench .NET hosts, CPU, working-set memory, and build queue depth in chat and settings.

## 1.3.78 - 2026-12-31

- Queue independent MSBuild invocations across both Workbench extensions and default to two parallel build workers.

## 1.3.77 - 2026-12-31

- Prepare change reviews faster in large repositories. Git now reads only changed files instead of the whole worktree before each request.
- Open long conversations without blocking the Visual Studio interface while messages are converted.
- Restore the last conversation on startup even if the model list responds slowly.
- Reload the conversation list once per burst of status changes.

## 1.3.76 - 2026-12-31

- Document the shared worker CPU budget, scheduling defaults and their scope.

## 1.3.75 - 2026-12-31

- Set a shared 30% CPU budget for background workers, lower their priority and coordinate build and UI test concurrency in General settings.

## 1.3.74 - 2026-12-31

- Keep shared sessions running when another window disconnects during pipe setup.

## 1.3.73 - 2026-12-31

- Pause chat rendering when Visual Studio is minimized and reduce the refresh rate of the progress animation. Requests keep running in the background.

## 1.3.72 - 2026-12-31

- Choose Send or New line for the Enter key in General settings. Both chat views remember the choice. Ctrl+Enter sends and Shift+Enter inserts a line break.

## 1.3.71 - 2026-12-31

- Fold earlier progress updates while the current step is running. Keep the current tools, pending approvals and the user's choice to expand the list visible.
- Show progress in the classic chat's status line and preserve spaces and line breaks in the streamed answer.

## 1.3.70 - 2026-12-30

- Remove the file attachment command from document tabs. Editor and Solution Explorer actions remain available.

## 1.3.69 - 2026-12-30

- Interrupt running requests in the shared App Server when their window closes or Stop is not confirmed.
- Use separate workers for windows with different proxy, provider or model environment variables.
- Allow two minutes for inline edits and explain timeouts, unsupported profiles and CLI errors separately.
- Translate the comparison window, inline edit and command messages into all interface languages.
- Delete temporary Git snapshots and shell pages, including those left behind by earlier versions.

## 1.3.68 - 2026-12-30

- Share the background worker and compatible Codex App Server across Visual Studio instances by default.
- Keep a dedicated connection per window, coordinate quota checks and allow opting out in General settings.

## 1.3.67 - 2026-12-30

- Attach the file from a Visual Studio document tab directly to the current Codex draft from the tab's context menu.

## 1.3.66 - 2026-12-30

- Suggest the next task, a comparison of options, or a specific investigation based on the latest reply.
- Keep the regular chat placeholder when no useful suggestion is available.

## 1.3.65 - 2026-12-28

- Send long pasted text directly with chat messages and queued follow-ups.
- Show a temporary status in the composer while files or configuration are loading.

## 1.3.64 - 2026-12-27

- Show local reset times and time remaining for each reported limit when hovering over or focusing the usage percentage.

## 1.3.63 - 2026-12-27

- Offer local spelling suggestions for the selected language when you right-click a word in the chat composer.

## 1.3.62 - 2026-12-27

- Refresh Codex account usage and limit warnings in the background every five minutes.

## 1.3.61 - 2026-12-27

- Load the selected solution’s chat from a fresh WebView page when switching back to a previously opened solution.

## 1.3.60 - 2026-12-27

- Refresh the conversation list and composer when switching Visual Studio solutions.
- Clear the current draft and its attachments when starting a fresh chat with /clear, /new or /reset.
- Build CI and release packages with Visual Studio 2026 and the .NET SDK pinned in global.json.

## 1.3.59 - 2026-12-26

- Restore the active solution’s chat and refresh the history when switching workspaces.
- Use /help, /clear, /new, /reset, /history, /rename, /compact, /stop and /settings in the composer.
- Save model and reasoning selections from the chat and forward changes for the next turn.

## 1.3.58 - 2026-12-26

- Wrap file attachments into compact rows in the chat composer. Scroll vertically through longer lists and remove each file with its own button.

## 1.3.57 - 2026-12-26

- Restore the last viewed local chat when Codex Workbench opens. Keep the selection per workspace and fall back to the most recently updated eligible chat.
- Preserve the current conversation when focusing the composer.
- Add the Codex Workbench Solution Explorer submenu screenshot to the README.

## 1.3.56 - 2026-12-26

- Restore the Codex Workbench submenu on Solution Explorer file nodes using a dedicated command group. Keep the display label separate from the canonical command name.

## 1.3.55 - 2026-12-26

- Display **Codex Workbench** as the submenu label in the editor and Solution Explorer.

## 1.3.54 - 2026-12-26

- Place the Codex submenu in the standard Open group for file selections in Solution Explorer. Register the submenu for nested file content nodes and refresh the Visual Studio menu resource version.

## 1.3.53 - 2026-12-26

- Add a Codex context menu to the editor and Solution Explorer with actions for code explanations, unit tests, reviews, change reviews, commit messages and pull request descriptions.
- Add inline editing with Alt+7 and a preview before applying a replacement. Alt+K appends the editor selection to the current chat draft.

## 1.3.52 - 2026-12-25

- Preserve the app-server method when forwarding direct CLI requests from the WebView. This restores the account usage percentage in the composer. The Usage button now opens the overview even when limit data is unavailable.

## 1.3.51 - 2026-12-25

- Show Codex account usage in the composer with a dismissible warning at 90%, a separate notice at 100%, and a localized overview of the available usage windows and their reset times.

## 1.3.50 - 2026-12-23

- Determine the follow-up suggestion language from the actual user request, excluding English attachment and context headings generated by the WebView. Extract the request before truncating it for AI inference, including when a long attachment context precedes a short prompt.

## 1.3.49 - 2026-12-23

- Improve follow-up suggestion language detection for multilingual conversations, short prompts and technical terms. Generate suggestions in the conversation language and fall back to a localized suggestion if the AI returns a clearly different language.

## 1.3.48 - 2026-12-21

- Add Keep All to the native inline diff review. Keep accepts the selected file and advances to the next remaining file, while Keep All closes the comparison and preserves the current workspace contents.

## 1.3.47 - 2026-12-21

- Insert folder names from Solution Explorer and Windows Explorer into the chat draft, including virtual folders. Keep individual file drops as attachments and never complete a source move or link.

## 1.3.46 - 2026-12-21

- Accept Solution Explorer project-root drags that offer only Move or Link, insert the project name into the draft, and report no completed move or link to Visual Studio.

## 1.3.45 - 2026-12-21

- Fix assistant image previews on Windows by resolving URL-style drive paths, file URIs and filesystem media URLs before reading the image bytes.

## 1.3.44 - 2026-12-20

- Accept Solution Explorer project-root drop formats and insert the corresponding project or solution names into the chat draft.

## 1.3.43 - 2026-12-20

- Add a localized Clear button to the composer footer to discard the current draft text and all attachments in one action.

## 1.3.42 - 2026-12-20

- Register native drop targets on the WebView2 browser's child windows and refresh their registrations when Chromium recreates them.
- Save the chat zoom factor across Visual Studio sessions and newly opened chat windows.

## 1.3.41 - 2026-12-20

- Register the windowed chat browser directly as an OLE drop target for Windows Explorer files and Visual Studio project references, retaining sharp text rendering.

## 1.3.40 - 2026-12-20

- Render chat directly in a windowed WebView2 and use the Visual Studio environment font and size. Keep native file drops in WPF and show drop feedback inside the browser.

## 1.3.39 - 2026-12-20

- Hide horizontal overflow on the conversation scroll container while retaining vertical scrolling and independent code-block scrollbars.

## 1.3.38 - 2026-12-20

- Align the docked composition WebView with physical screen pixels to reduce text blur at fractional DPI and pane positions.

## 1.3.37 - 2026-12-20

- Respect the browser click count in the chat editor so double-clicks select words and triple-clicks select paragraphs.

## 1.3.36 - 2026-12-19

- Validate every displayed patch location before applying Undo or Redo, including changes to empty files.
- Recheck queued messages before sending, preserve independent conversation queues, and coordinate send claims across Visual Studio processes.
- Finish worktree capture before starting the next turn so consecutive shell turns retain their own comparisons.
- Resolve escaped file links with line and column positions, and attach supported native image drops as images.
- Request AI follow-up suggestions only while the composer can display them.
- Publish the test worker automatically and require worker supervision in the regression suite.

## 1.3.35 - 2026-12-19

- Automatically send queued follow-ups in order using a shared host send lock, including after completed turns without an assistant text response.
- Prevent horizontal scrolling at the outer chat viewport.

## 1.3.34 - 2026-12-19

- Support dropping multiple files from Windows Explorer and Visual Studio Solution Explorer into the chat, with removable file attachments and localized drop feedback. Eliminate the Shift modifier and resolve native file paths through the WebView2 host.

## 1.3.33 - 2026-12-18

- Improve third-party Visual Studio theme adaptation using the active control, menu, selection, and tooltip colors. Apply the palette throughout the WebView, update it on live theme changes, and correct low-contrast text.

## 1.3.32 - 2026-12-18

- Fix a composer error caused by the AI suggestion request colliding with the local approval state. Keep the local suggestion available if the AI request fails.

## 1.3.31 - 2026-12-18

- Generate contextual follow-up suggestions with the selected Codex model in an isolated ephemeral CLI invocation. Retain the local suggestion as a fallback and add a persistent multilingual AI suggestions switch.

## 1.3.30 - 2026-12-18

- Show follow-up suggestions automatically as semi-transparent grey text in the empty composer. Accept with Tab or start typing to use your own draft.

## 1.3.29 - 2026-12-18

- Add a persistent, multilingual Show follow-up suggestions option, enabled by default. Apply changes immediately across open chat windows.
- Show suggestions after completed responses even in compact composers and after conversation hydration.

## 1.3.28 - 2026-12-18

- Add contextual follow-up drafts in the local chat composer, with Tab acceptance, dismissal, and multilingual suggestions. Drafts are derived from the completed conversation and edited files.

## 1.3.27 - 2026-12-18

- Resolve chat file references against the conversation workspace and navigate to the specified line and column in Visual Studio.
- Keep the live context usage popover accessible, with a larger hover area and an explicit unavailable state.

## 1.3.26 - 2026-12-18

- Add a persistent, localized Show tooltips option for the WebView and classic interface. Enabled by default.

## 1.3.25 - 2026-12-18

- Add explanatory tooltips for composer features, reasoning effort, follow-up actions, and classic interface settings in English and German.

## 1.3.24 - 2026-12-16

- Use the selected purple ribbon brain logo in the Marketplace and README. Render a dedicated 16-pixel menu icon and refresh the menu resource on upgrade.

## 1.3.23 - 2026-12-16

- Restore Visual Studio command icons using a purple bitmap drawn on the 16-pixel menu grid. Refresh the menu resource on upgrade.

## 1.3.22 - 2026-12-16

- Render Visual Studio command icons from a transparent vector at the requested display scale. Preserve the purple colors without a marker pixel.

## 1.3.21 - 2026-12-16

- Use the purple Synapse logo on a transparent background for the Marketplace, README, and Visual Studio commands.
- Shorten the Visual Studio menu entry and tool window title to Codex Workbench.

## 1.3.20 - 2026-12-16

- Update the extension and documentation links to the renamed CodexWorkbench GitHub repository.

## 1.3.19 - 2026-12-16

- Use the Cortex logo for the Extension Manager, Visual Studio commands, and README.

## 1.3.18 - 2026-12-16

- Add the Synapse logo to the Extension Manager, Visual Studio commands, and README.

## 1.3.17 - 2026-12-16

- Rename the extension to Codex Workbench for Visual Studio across the IDE, Windows file properties, Marketplace listing, and new GitHub releases. Retain the VSIX identity for upgrades.

## 1.3.16 - 2026-12-16

- Add a Visual Studio runtime diagnostics view with the app server state, worker PID and versions, CLI path, and startup errors.

## 1.3.15 - 2026-12-16

- Review separate change blocks in the native diff with individual Keep, Undo and Redo actions.
- Preview a local text file and add its contents or a selection to the current chat draft.

## 1.3.14 - 2026-12-16

- Open the native diff after an interrupted Codex turn when a shell command changed tracked or new files in the Git worktree.

## 1.3.13 - 2026-12-16

- Add the fork's product name, publisher, and copyright attribution to the Windows file properties of the external worker. Retain the original project's copyright notice.

## 1.3.12 - 2026-12-15

- Give the Martinsson fork its own VSIX identity, publisher, display name, and Visual Studio registrations. Extension Manager can show the fork as a separate entry with links to its GitHub repository.

## 1.3.11 - 2026-12-15

- Run the local Codex app server under the packaged self-contained .NET 11 worker. It forwards the existing JSON-RPC and error streams, preserves the configured launch environment, and stops the server process tree when the host disconnects.
- Document the fork's native diff, Git snapshots, process architecture, and release workflow in its own README, with the original author and copyright retained.

## 1.3.10 - 2026-12-15

- Open a native inline comparison after a Codex turn changes files through shell commands in a Git working tree. Keep preserves the file, Undo reverses the displayed change against the pre-turn state, and Redo reapplies it from the same view.
- Ship the Git snapshot worker as a self-contained .NET 11 executable for Windows x64. Visual Studio continues to host the VSSDK extension on .NET Framework.

## 1.3.9 - 2026-12-15

- Open Codex file changes in the Visual Studio inline editor with a bottom bar to keep changes or undo the displayed patch in an existing local file.
- Preserve optional model and reasoning metadata when the CLI supplies a null collaboration mode.

## 1.3.8 - 2026-10-23

### Fixed
- Image attachments from the picker, clipboard, drag-and-drop and classic composer now preserve actual image content. Binary reads expose the field expected by the shipped WebView; pasted filenames are no longer mistaken for filesystem paths (#25).
- Structured image inputs are validated, deduplicated and converted to inline data for both new and steered turns. File signatures determine the media type, BMP is converted to PNG, and bounded reads prevent oversized attachments. Mentioning a filename in text does not upload it.
- Missing CLI sign-in now offers installation with consent, respects custom executable paths, and never prompts during background startup probes (#24). Installer processes have bounded execution, cancellation and output, and refreshed PATH entries are deduplicated.
- Automatic compaction uses the latest per-conversation usage, including zero. Lower usage, a new turn or disabling the setting cancels pending compaction; duplicate completions and cooldowns are respected (#23).
- Updated the build-only MessagePack override to 3.1.9 for the strict dependency audit.

### Validation
- Passed 191 .NET tests and 8 behavior tests against the shipped WebView assets.
- Passed locked dependency restore, strict NuGet auditing, Release packaging and installed-file integrity verification.
- Installed and manually tested in Visual Studio 2026, with user acceptance before publication.

### Contributors
- Billy Martin (@BillyMartin1964): PR #26, the missing CLI report (#24), image investigation and proposed fixes adapted in this version.
- @maghilum: image attachment report (#25).
- @jtownzen-42: automatic compaction reproduction and initial fix suggestion (#23).
- See [CONTRIBUTORS.md](CONTRIBUTORS.md) for links to the reports and incorporated contribution.

## 1.3.7 - 2026-09-30

### Changed
- Renamed the extension to Codex Community Connector and replaced the Marketplace and command icons with the supplied community logo.
- Kept the extension identity and canonical command names so existing settings, shortcuts, and upgrades remain compatible.
- Updated Extension Manager metadata to describe Codex Community Connector as an independent community project using the local Codex CLI.
- Set the package's More Information URL and the author link in the Marketplace overview to https://rodrigojager.com, without www.
- Included the current changelog in the VSIX as ReleaseNotes.txt and linked the Extension Manager release notes to this packaged file.
- Updated the current product name in third-party notices while retaining historical changelog entries.

### Fixed
- The chat selector's actual reasoning-label component now renders Max and Ultra instead of empty entries; existing localized labels remain unchanged.
- Chat reasoning validation now follows the selected model's runtime-supported values, so Max and Ultra are retained after selection and unsupported efforts remain excluded.
- Automatic diff updates only update an open artifact for the same conversation; they no longer open unsolicited editor tabs or move focus.
- Model discovery follows catalog pagination and sends the hidden-model preference, preserving runtime capabilities and model announcement metadata.
- Added GPT-6.1 Sol, GPT-6 Astra, GPT-6 Sol, and GPT-6 Luna to the fallback catalog while retaining previous choices and saved selections.
- The frozen composer displays Max and Ultra reasoning labels and reuses its existing icon styling.
- Custom-provider authentication fallback resolves the active profile, waits for configuration inspection, and preserves explicit app-server authentication decisions and account metadata.
- Native codex.exe installations are discovered after the existing codex.cmd lookups, without substituting explicit paths or changing the preference for an existing npm installation.
- Frozen WebView assets use a versioned cache origin while the shell origin and persisted state remain stable.

### Validation
- Added behavior tests for diff lifecycle, pagination, provider authentication, executable selection, and the shipped WebView model controls.
- Added regression tests covering the label component and validation functions used by the chat selector for Sol, Astra, Luna, and future runtime efforts.
- Added a read-only local runtime probe; it does not submit prompts or start inference turns.

## 1.3.4 - 2026-07-22

### Corrige a alternativa visual e torna os diagnósticos úteis
- Recupera a interface moderna em etapas: WebView2 windowed, WebView2 composition
  e um perfil WebView2 isolado antes de recorrer à interface clássica WPF.
- Detecta quando a navegação termina mas a interface não envia o sinal de pronta,
  registra cada tentativa e oferece a ação "Tentar a interface moderna novamente".
- Mantém uma falha da janela de Configurações isolada, sem trocar o chat principal
  para a interface clássica.
- Tenta novamente a interface oficial após reiniciar o Visual Studio, sem deixar
  uma falha transitória prender as próximas sessões à interface clássica.
- Aceita erros simples retornados por providers personalizados e mostra a mensagem
  real em vez de falhar ao interpretar o JSON.
- Registra o ciclo do app-server, requests, respostas e stderr quando os
  diagnósticos estão habilitados, sem incluir o prompt ou os parâmetros enviados.
- Abre a interface clássica de configurações diretamente em uma seção utilizável.

## 1.3.3 - 2026-07-18

### Deixa o chat mais confiável em modo dock e em janela
- Melhora o funcionamento do painel ao encaixar, soltar ou mover a janela do
  Codex dentro do Visual Studio.
- Aprende qual interface funciona melhor no computador atual e começa por ela
  nas próximas sessões, usando a alternativa automaticamente quando necessário.
- Mantém apenas uma interface carregada por vez e preserva as melhorias de
  velocidade da versão anterior.
- Evita recarregamentos desnecessários enquanto o painel permanece na mesma
  janela do Visual Studio.
- Adiciona logs de diagnóstico opcionais em **Configurações > Geral**, sem exigir
  reinicialização e sempre desligados por padrão.
- Corrige a exibição dessa opção na tela de configurações e mantém os arquivos
  locais com rotação automática.
- Os logs evitam credenciais em formatos comuns, mas ainda devem ser revisados
  antes de serem compartilhados publicamente.
- Amplia os testes automáticos para evitar regressões no dock, na alternativa
  automática, nos logs e no pacote de instalação.

## 1.3.1 - 2026-07-16

### Melhora o desempenho e a estabilidade da janela do Codex
- Reduz a lentidão do editor enquanto a janela do Codex está aberta.
- Evita o carregamento simultâneo de duas interfaces.
- Mantém a interface anterior como alternativa caso a principal não carregue.
- Posterga a abertura automática até o Visual Studio estar pronto.
- Melhora o encerramento e a liberação dos recursos da extensão.
- Adiciona testes para evitar que esses problemas retornem.

## 1.3.0 - 2026-07-11

### Added
- VS Code-style Codex header, composer controls, and accessible settings detail panel.
- Visual Studio command parity for opening the sidebar, starting a new Codex agent, adding editor selections/files to the current thread, running `/review`, and asking Codex to implement selected context.
- Context menu entries for editor selections and Solution Explorer files.
- VS Code-compatible extension settings for composer Enter behavior, follow-up mode, review delivery, and open-on-startup.
- Automated tests for app-server arguments, path containment/indexing, and protected settings persistence.
- Windows CI for locked restore, NuGet audit, tests, warning-free build, VSIX packaging, and package verification.
- Optional release signing through Microsoft's Sign CLI when repository signing credentials are configured.
- Bounded official-WebView history with explicit older-message batches, display-only payload limits, and responsive history controls.
- Manual conversation compaction and optional automatic compaction at 85% context usage.

### Changed
- Enter now sends from the composer by default, while Shift+Enter inserts a newline and Ctrl+Enter remains an explicit send shortcut.
- Updated the integration to the current Codex app-server methods for plugins, reviews, steering, approvals, permissions, elicitation, and logout.
- Updated Visual Studio, WebView2, Newtonsoft.Json, Community Toolkit, and transitive MessagePack dependency baselines.
- Updated the embedded Mermaid bundle to 11.15.0 and added packaged third-party notices.
- Sensitive settings and prompt history are now protected with Windows DPAPI and saved atomically.
- Authentication guidance now makes per-user `codex login` the recommended path, and the official WebView no longer receives `OPENAI_API_KEY` from the Visual Studio process.
- Refreshed fallback model choices from the installed Codex 0.144 catalog, with GPT-5.6 Sol as the default for new settings.
- Localized the new model, IDE-command, history, Markdown, and skill-scope UI across all five supported languages.

### Fixed
- Managed MCP servers now use dotted `-c` overrides accepted by current Codex CLI versions.
- Cancellation, queued follow-ups, one-shot attachments, server restart, and stale process callbacks no longer race each other.
- Solution file search is asynchronous, cached, cancellable, bounded, and excludes generated directories and reparse points.
- Quoted `@file` mentions, paths containing spaces, drive-root containment, and dynamic Markdown fences are handled correctly.
- Mermaid preview navigation, CSP, messages, external links, and URL schemes are restricted to trusted values.
- Package, manifest, assembly, and app-server client versions now share one committed version source.
- Clearing prompt history no longer merges the deleted entries back from disk.
- Settings coordination now uses a deterministic cross-process mutex, while malformed-file preservation no longer mislabels transient I/O failures as corruption.
- PowerShell executable paths, command resolution timeouts, skill directory boundaries, and `.system` scope detection are handled correctly.
- Changing the extension language no longer changes the Visual Studio process culture.
- Rendered Mermaid diagrams are frozen after their first valid layout so inactive messages do not retain WebView2 instances.
- Extremely long conversations no longer hydrate their entire history automatically, and large tool/assistant streams are bounded only in the visual copy.
- WebView event dispatch and UI-thread transitions no longer rely on `async void` or unobserved dispatcher operations.
- The official WebView now receives the active Visual Studio document, active selection, and open tabs using its expected IDE-context contract, with an editor-view fallback while focus is in the chat.
- The requested model and reasoning effort are now supplied as host runtime metadata so the assistant can identify the selected model without exposing synthetic text as the user's message.
- Codex settings now open as an independent document-well tab, leaving chat accessible while changes persist immediately and invalidate every active WebView consumer.
- Recent task history now uses a bounded local-history popover in Visual Studio, avoiding the incompatible cloud-task component without requiring a ChatGPT web-session credential.
- VSIX verification now rejects credential files and private signing material before release.

## 1.2.1 - 2026-05-01

### Changed
- Updated the VSIX manifests shipped with the extension package.
- Refreshed the packaged extension metadata so the published release carries the new manifest content.

## 1.2.0 - 2026-05-01

### Added
- Inline rename for saved conversations in the history lists, preserving the original Codex/GPT thread ID so existing context resumes normally.
- Keyboard shortcut registration for the main `View.VisualCodexStudio` command, with the command exposed through Visual Studio keyboard settings.
- Shared history item template across recent, visible, and full history lists to keep rename and delete actions consistent.

### Changed
- Renamed the extension branding to `Visual Codex Studio`.
- Updated the extension icon used by the VSIX package, installed extensions list, and Marketplace metadata.
- Updated the `View > Codex` command icon to use the custom ChatGPT/Codex visual asset.
- Refined the history UX so saved conversations can carry meaningful labels without affecting their backing thread identity.
- Reworked chat message presentation to use a virtualized list surface instead of rendering the whole conversation in a single stacked panel.
- Buffered assistant output updates and switched large message list refreshes to batch operations to reduce UI churn in long conversations.

### Fixed
- Restored the rate-limit usage indicator as a proper donut chart instead of a stretched shape.
- Fixed the thread rename UI so it no longer breaks tool window loading at runtime.
- Reduced chat layout jumps during interactions such as copying content while keeping markdown rendering and collapse/expand behavior intact.
