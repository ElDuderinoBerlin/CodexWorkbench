using System.Globalization;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexContextPromptsTests
{
    [Theory]
    [InlineData("Explain", "Explain the selected")]
    [InlineData("Tests", "Write unit tests")]
    [InlineData("Review", "Review the selected")]
    [InlineData("ReviewChanges", "Review staged")]
    [InlineData("Commit", "Do not commit")]
    [InlineData("PullRequest", "Do not publish")]
    public void ContextActionsPreserveSelectionAndRequestTheConfiguredLanguage(string action, string instruction)
    {
        const string context = "@\"My Project/Example.cs\"\n@Other.cs";
        var command = (CodexContextAction)System.Enum.Parse(typeof(CodexContextAction), action);
        var draft = CodexContextPrompts.Build(command, context, CultureInfo.GetCultureInfo("de-DE"));
        Assert.Contains(instruction, draft);
        Assert.Contains("Respond in German", draft);
        Assert.EndsWith(context, draft);
    }

    [Fact]
    public void AddIncludesOnlyTheSelectedContext()
    {
        const string context = "@Project.csproj";
        Assert.Equal(context, CodexContextPrompts.Build(CodexContextAction.Add, context, CultureInfo.InvariantCulture));
    }
}
