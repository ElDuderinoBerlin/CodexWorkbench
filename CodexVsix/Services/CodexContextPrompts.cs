using System;
using System.Globalization;

namespace CodexVsix.Services;

internal enum CodexContextAction
{
    Add,
    Explain,
    Tests,
    Review,
    ReviewChanges,
    Commit,
    PullRequest
}

internal static class CodexContextPrompts
{
    internal static string Build(CodexContextAction action, string context, CultureInfo culture)
    {
        if (action == CodexContextAction.Add) return context;

        var instruction = action switch
        {
            CodexContextAction.Explain => "Explain the selected code or project, its purpose and important dependencies. Do not edit files.",
            CodexContextAction.Tests => "Write unit tests for the selected code using the existing test framework and conventions. Cover relevant edge cases and run the affected tests.",
            CodexContextAction.Review => "Review the selected code for bugs and regressions. Report findings with file and line references. Do not edit files.",
            CodexContextAction.ReviewChanges => "Review staged, unstaged and untracked changes in the selected scope. Report concrete bugs and missing tests with file and line references. Do not change files or Git state.",
            CodexContextAction.Commit => "Suggest a concise commit message for the staged changes in the selected scope, or the working tree changes if nothing is staged. Follow the repository's conventions. Do not commit or change files.",
            CodexContextAction.PullRequest => "Draft a pull request title and description for the selected scope. Compare the current branch with its merge base on the target branch. Summarize changes, risks and verified tests. Do not publish or change files.",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        var language = culture.TwoLetterISOLanguageName;
        if (language != "en") instruction += " Respond in " + culture.EnglishName + ".";
        return instruction + Environment.NewLine + Environment.NewLine + context;
    }
}
