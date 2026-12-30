using System;
using System.ComponentModel.Design;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodexVsix.Services;
using CodexVsix.UI;
using CodexVsix.ViewModels;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.Win32;

namespace CodexVsix;

internal sealed class CodexIdeCommands
{
    private readonly AsyncPackage _package;
    private readonly SolutionContextService _solutionContextService = new();

    private CodexIdeCommands(AsyncPackage package, OleMenuCommandService commandService)
    {
        _package = package;
        var tab = new OleMenuCommand((_, _) =>
            package.JoinableTaskFactory.RunAsync(AttachDocumentTabAsync).FileAndForget("CodexVsix/AttachDocumentTab"),
            new CommandID(new Guid(GuidList.CommandSetString), PackageIds.AttachDocumentTabCommand));
        tab.BeforeQueryStatus += (_, _) =>
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            tab.Text = new LocalizationService().AttachDocumentTabLabel;
            tab.Enabled = SolutionContextService.GetDocumentTabPath() is not null;
        };
        commandService.AddCommand(tab);
        AddCommand(commandService, PackageIds.OpenSidebarCommand, ExecuteOpenSidebarAsync);
        AddCommand(commandService, PackageIds.NewCodexAgentCommand, ExecuteNewAgentAsync);
        AddCommand(commandService, PackageIds.AddSelectionToThreadCommand, ExecuteAddSelectionAsync);
        AddCommand(commandService, PackageIds.EditInlineCommand, ExecuteInlineEditAsync);
        AddCommand(commandService, PackageIds.AddFileToThreadCommand, () => ExecuteContextActionAsync(CodexContextAction.Add));
        AddCommand(commandService, PackageIds.ExplainCommand, () => ExecuteContextActionAsync(CodexContextAction.Explain));
        AddCommand(commandService, PackageIds.WriteUnitTestsCommand, () => ExecuteContextActionAsync(CodexContextAction.Tests));
        AddCommand(commandService, PackageIds.ReviewCommand, () => ExecuteContextActionAsync(CodexContextAction.Review));
        AddCommand(commandService, PackageIds.ReviewChangesCommand, () => ExecuteContextActionAsync(CodexContextAction.ReviewChanges));
        AddCommand(commandService, PackageIds.SuggestCommitCommand, () => ExecuteContextActionAsync(CodexContextAction.Commit));
        AddCommand(commandService, PackageIds.WritePullRequestCommand, () => ExecuteContextActionAsync(CodexContextAction.PullRequest));
        AddCommand(commandService, PackageIds.ReviewSelectionCommand, ExecuteReviewSelectionAsync);
        AddCommand(commandService, PackageIds.ImplementTodoCommand, ExecuteImplementTodoAsync);
        AddCommand(commandService, PackageIds.OpenCodexSettingsCommand, ExecuteOpenSettingsAsync);
        AddCommand(commandService, PackageIds.AttachTextToCodexCommand, ExecuteAttachTextAsync);
        AddCommand(commandService, PackageIds.ShowCodexRuntimeDiagnosticsCommand, ExecuteRuntimeDiagnosticsAsync);
    }

    public static async Task InitializeAsync(AsyncPackage package)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        var commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
        if (commandService is not null)
        {
            _ = new CodexIdeCommands(package, commandService);
        }
    }

    private static void AddCommand(OleMenuCommandService commandService, int commandId, Func<Task> executeAsync)
    {
        var menuCommand = new MenuCommand(
            (_, _) => executeAsync().FileAndForget("CodexVsix/IdeCommand"),
            new CommandID(new Guid(GuidList.CommandSetString), commandId));
        commandService.AddCommand(menuCommand);
    }

    private async Task ExecuteOpenSidebarAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = await ShowCodexAsync();
        if (!CodexOfficialWebViewHostRegistry.TryFocusComposer())
        {
            viewModel.RequestComposerFocus();
        }
    }

    private async Task ExecuteNewAgentAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = await ShowCodexAsync();
        if (!CodexOfficialWebViewHostRegistry.TryStartNewConversation())
        {
            viewModel.StartNewAgentFromIdeCommand();
        }
    }

    private async Task AttachDocumentTabAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var path = SolutionContextService.GetDocumentTabPath();
        if (path is null)
        {
            ShowMessage(new LocalizationService().SelectFileOrOpenFileMessage);
            return;
        }

        var viewModel = await ShowCodexAsync();
        var attached = await CodexOfficialWebViewHostRegistry.TryAttachDocumentAsync(path);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        if (attached is null) await viewModel.AddAttachmentAsync(path);
        else if (!attached.Value) ShowMessage(viewModel.Localization.AttachDocumentTabError);
    }

    private async Task ExecuteAddSelectionAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = CodexViewModelHost.GetOrCreate();
        var context = BuildSelectionContext(viewModel, includeInstruction: false);
        if (string.IsNullOrWhiteSpace(context))
        {
            ShowMessage(viewModel.Localization.SelectCodeOrOpenFileMessage);
            return;
        }

        await AppendDraftAsync(context);
    }

    private async Task ExecuteInlineEditAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = CodexViewModelHost.GetOrCreate();
        if (!CodexInlineEdit.TryOpen(viewModel, _package.DisposalToken))
            ShowMessage("Select a single editable passage of up to 6,000 characters or place the caret on a non-empty line.");
    }

    private async Task ExecuteContextActionAsync(CodexContextAction action)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = CodexViewModelHost.GetOrCreate();
        var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
        var editor = dte?.ActiveWindow?.Type == EnvDTE.vsWindowType.vsWindowTypeDocument;
        var context = editor && action is CodexContextAction.Add or CodexContextAction.Explain
            or CodexContextAction.Tests or CodexContextAction.Review
            ? BuildSelectionContext(viewModel, includeInstruction: false)
            : string.Empty;
        if (string.IsNullOrWhiteSpace(context))
        {
            var root = viewModel.Settings.WorkingDirectory;
            var paths = editor ? Array.Empty<string>() : _solutionContextService.GetSelectedItemPathsForPrompt(root);
            if (paths.Count == 0)
            {
                var path = editor ? _solutionContextService.GetActiveDocumentPath() : dte?.Solution?.FullName;
                if (!string.IsNullOrWhiteSpace(path))
                    paths = new[] { _solutionContextService.FormatPathForPrompt(root, path!) };
            }
            context = string.Join(Environment.NewLine, paths.Select(FormatFileMention));
        }
        if (string.IsNullOrWhiteSpace(context))
        {
            ShowMessage(viewModel.Localization.SelectFileOrOpenFileMessage);
            return;
        }

        await AppendDraftAsync(CodexContextPrompts.Build(action, context, viewModel.Localization.Culture));
    }

    private async Task AppendDraftAsync(string draft)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = await ShowCodexAsync();
        var appended = await CodexOfficialWebViewHostRegistry.TryAppendComposerAsync(draft);
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        if (appended is null) viewModel.AppendComposerContextFromIdeCommand(draft);
        else if (!appended.Value) ShowMessage("Open an editable Codex conversation and try again.");
    }

    private async Task ExecuteReviewSelectionAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = await ShowCodexAsync();
        var context = BuildSelectionContext(viewModel, includeInstruction: true);
        if (string.IsNullOrWhiteSpace(context))
        {
            ShowMessage(viewModel.Localization.SelectCodeForReviewMessage);
            viewModel.RequestComposerFocus();
            return;
        }

        var prompt = "/review" + Environment.NewLine + Environment.NewLine + context;
        if (CodexOfficialWebViewHostRegistry.TryPrefillComposer(prompt))
        {
            return;
        }

        if (string.Equals(viewModel.Settings.ReviewDelivery, "detached", StringComparison.OrdinalIgnoreCase))
        {
            viewModel.StartNewAgentFromIdeCommand();
        }

        viewModel.ReplaceComposerPromptFromIdeCommand(prompt);
    }

    private async Task ExecuteImplementTodoAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = await ShowCodexAsync();
        var context = BuildSelectionContext(viewModel, includeInstruction: true);
        if (string.IsNullOrWhiteSpace(context))
        {
            context = BuildFileContext(viewModel);
        }

        if (string.IsNullOrWhiteSpace(context))
        {
            ShowMessage(viewModel.Localization.OpenFileOrSelectTodoMessage);
            viewModel.RequestComposerFocus();
            return;
        }

        var prompt = viewModel.Localization.ImplementWithCodexInstruction + Environment.NewLine + Environment.NewLine + context;
        if (!CodexOfficialWebViewHostRegistry.TryPrefillComposer(prompt))
        {
            viewModel.ReplaceComposerPromptFromIdeCommand(prompt);
        }
    }

    private async Task ExecuteOpenSettingsAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        CodexToolWindowManager.ShowSettingsToolWindow("agent");
    }

    private async Task ExecuteAttachTextAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var picker = new OpenFileDialog
        {
            Title = "Attach a text file to Codex",
            Filter = "Text files|*.txt;*.log;*.md;*.json;*.csv"
        };
        if (picker.ShowDialog() != true) return;

        try
        {
            var attachment = await CodexTextAttachment.ReadAsync(picker.FileName).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
            var preview = new CodexTextAttachmentDialog(attachment);
            if (preview.ShowModal() != true) return;

            var viewModel = await ShowCodexAsync();
            var draft = "File: " + attachment.Name + Environment.NewLine + Environment.NewLine
                + BuildFencedCode(attachment.Name, preview.SelectedText, preserveWhitespace: true);
            var appended = await CodexOfficialWebViewHostRegistry.TryAppendComposerAsync(draft);
            if (appended is null) viewModel.AppendComposerContextFromIdeCommand(draft);
            else if (!appended.Value) ShowMessage("Open an editable Codex conversation and try attaching the file again.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
            ShowMessage("Could not read the text attachment. " + ex.Message);
        }
    }

    private async Task ExecuteRuntimeDiagnosticsAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        var viewModel = CodexViewModelHost.GetOrCreate();
        var status = viewModel.ProcessService.GetRuntimeStatus();
        var configuredExecutable = viewModel.Settings.CodexExecutablePath;
        var environment = viewModel.Settings.EnvironmentVariables;

        var text = await Task.Run(() =>
        {
            var workerPath = CodexWorkerProcess.ExecutablePath;
            var workerVersion = File.Exists(workerPath) ? FileVersionInfo.GetVersionInfo(workerPath).FileVersion : null;
            var cli = status.ExecutablePath ?? CodexExecutableResolver.ResolveExecutableLocation(configuredExecutable, environment);
            var state = status.ProcessId is null ? "Stopped" : status.Ready ? "Ready" : "Starting";
            var process = status.ProcessId is null ? "—" : (status.Supervised ? "Worker PID " : "Direct app server PID ") + status.ProcessId.Value;
            return string.Join(Environment.NewLine, new[]
            {
                "VSIX: " + ExtensionInfo.Version,
                "App server: " + state,
                "Process: " + process,
                "Worker version: " + (workerVersion ?? "Unavailable"),
                "Worker path: " + workerPath,
                "Codex CLI: " + (string.IsNullOrWhiteSpace(cli) ? "Could not resolve " + configuredExecutable : cli),
                string.Empty,
                "Last startup error",
                string.IsNullOrEmpty(status.StartupError) ? "None" : status.StartupError
            });
        }, _package.DisposalToken).ConfigureAwait(false);

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        new CodexRuntimeDiagnosticsDialog(text).ShowModal();
    }

    private async Task<CodexToolWindowViewModel> ShowCodexAsync()
    {
        await CodexToolWindowManager.ShowMainToolWindowAsync();
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_package.DisposalToken);
        return CodexViewModelHost.GetOrCreate();
    }

    private string BuildSelectionContext(CodexToolWindowViewModel viewModel, bool includeInstruction)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var selection = _solutionContextService.GetActiveSelectionSnippetForPrompt();
        if (string.IsNullOrWhiteSpace(selection))
        {
            return string.Empty;
        }

        var workingDirectory = viewModel.Settings.WorkingDirectory;
        var activeDocument = _solutionContextService.GetActiveDocumentPath();
        var relativePath = string.IsNullOrWhiteSpace(activeDocument)
            ? viewModel.Localization.ActiveEditorLabel
            : _solutionContextService.FormatPathForPrompt(workingDirectory, activeDocument!);

        var builder = new System.Text.StringBuilder();
        if (includeInstruction)
        {
            builder.AppendLine(viewModel.Localization.IdeSelectionInstruction);
            builder.AppendLine();
        }

        builder.AppendLine("File: " + FormatFileMention(relativePath));
        builder.AppendLine();
        builder.AppendLine(BuildFencedCode(relativePath, selection));
        return builder.ToString().Trim();
    }

    private string BuildFileContext(CodexToolWindowViewModel viewModel)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var workingDirectory = viewModel.Settings.WorkingDirectory;
        var selectedItem = _solutionContextService.GetSelectedItemPathsForPrompt(workingDirectory).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(selectedItem))
        {
            return FormatFileMention(selectedItem!);
        }

        var activeDocument = _solutionContextService.GetActiveDocumentPath();
        if (string.IsNullOrWhiteSpace(activeDocument))
        {
            return string.Empty;
        }

        return FormatFileMention(_solutionContextService.FormatPathForPrompt(workingDirectory, activeDocument!));
    }

    private static string BuildFencedCode(string path, string content, bool preserveWhitespace = false)
    {
        var language = GetFenceLanguage(path);
        var normalizedContent = preserveWhitespace ? content : content.Trim();
        var longestBacktickRun = 0;
        var currentRun = 0;
        foreach (var character in normalizedContent)
        {
            currentRun = character == '`' ? currentRun + 1 : 0;
            longestBacktickRun = Math.Max(longestBacktickRun, currentRun);
        }

        var fence = new string('`', Math.Max(3, longestBacktickRun + 1));
        return fence + language + Environment.NewLine + normalizedContent + Environment.NewLine + fence;
    }

    private static string FormatFileMention(string path)
    {
        var normalized = (path ?? string.Empty).Replace('\\', '/');
        return normalized.Any(char.IsWhiteSpace)
            ? "@\"" + normalized.Replace("\"", "\\\"") + "\""
            : "@" + normalized;
    }

    private static string GetFenceLanguage(string path)
    {
        var extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return extension switch
        {
            "cs" => "csharp",
            "csproj" => "xml",
            "vb" => "vbnet",
            "js" => "javascript",
            "ts" => "typescript",
            "tsx" => "tsx",
            "jsx" => "jsx",
            "xaml" => "xml",
            "props" => "xml",
            "targets" => "xml",
            "json" => "json",
            "md" => "markdown",
            "ps1" => "powershell",
            "cmd" => "batch",
            "bat" => "batch",
            _ => extension
        };
    }

    private void ShowMessage(string message)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        VsShellUtilities.ShowMessageBox(
            _package,
            message,
            "Codex",
            OLEMSGICON.OLEMSGICON_INFO,
            OLEMSGBUTTON.OLEMSGBUTTON_OK,
            OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
    }
}
