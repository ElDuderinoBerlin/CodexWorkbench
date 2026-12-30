using System;
using System.Linq;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexAiFollowUpSuggestionTests
{
    [Fact]
    public void PromptIsBoundedAndUsesConversationLanguage()
    {
        var prompt = CodexAiFollowUpSuggestion.BuildPrompt(new JObject
        {
            ["language"] = "de",
            ["userText"] = new string('u', 3000),
            ["assistantText"] = new string('a', 7000) + "Review next phase.",
            ["files"] = new JArray(Enumerable.Range(0, 20).Select(i => "File" + i + ".cs"))
        });

        Assert.NotNull(prompt);
        Assert.Contains("Use German", prompt);
        Assert.Contains("Review next phase.", prompt);
        Assert.Contains("File7.cs", prompt);
        Assert.DoesNotContain("File8.cs", prompt);
        Assert.DoesNotContain(new string('u', 2401), prompt);
        Assert.DoesNotContain(new string('a', 6401), prompt);
        Assert.Null(CodexAiFollowUpSuggestion.BuildPrompt(new JObject()));
    }

    [Fact]
    public void PromptIncludesOnlyTheTwoLatestBoundedExchanges()
    {
        var prompt = CodexAiFollowUpSuggestion.BuildPrompt(new JObject
        {
            ["assistantText"] = "Next step is to implement Search.",
            ["recentTurns"] = new JArray(
                new JObject { ["user"] = "Old topic" },
                new JObject { ["user"] = "Only targeted tests." },
                new JObject { ["user"] = new string('u', 800), ["assistant"] = new string('a', 1000) + "Search is next." })
        });
        Assert.NotNull(prompt);
        Assert.DoesNotContain("Old topic", prompt);
        Assert.Contains("Only targeted tests.", prompt);
        Assert.Contains("Search is next.", prompt);
        Assert.DoesNotContain(new string('u', 701), prompt);
        Assert.DoesNotContain(new string('a', 901), prompt);
        Assert.Contains("return exactly NONE", prompt);
    }

    [Fact]
    public void PromptUsesUiLanguageOnlyWhenConversationLanguageIsUnclear()
    {
        var prompt = CodexAiFollowUpSuggestion.BuildPrompt(new JObject
        {
            ["language"] = "en",
            ["languageFromConversation"] = false,
            ["userText"] = "Phase 5",
            ["assistantText"] = "Die Prüfung ist abgeschlossen."
        });

        Assert.Contains("Match the natural language of the user's message", prompt);
        Assert.Contains("Use English if neither establishes a language", prompt);
    }

    [Fact]
    public void PromptExcludesGeneratedAttachmentContextBeforeTruncation()
    {
        var prompt = CodexAiFollowUpSuggestion.BuildPrompt(new JObject
        {
            ["language"] = "de",
            ["userText"] = "# Files mentioned by the user:\n" + new string('x', 3500)
                + "\n## My request for Codex:\nfertig machen ausser Zweit-Monitor-Test",
            ["assistantText"] = "Die Prüfung ist abgeschlossen."
        });

        Assert.Contains("fertig machen ausser Zweit-Monitor-Test", prompt);
        Assert.DoesNotContain("Files mentioned by the user", prompt);
        Assert.DoesNotContain(new string('x', 10), prompt);
    }

    [Fact]
    public void ArgumentsUseTheSelectedModelInAnEphemeralReadOnlyInvocation()
    {
        var arguments = CodexAppServerCommandLine.SplitArguments(
            CodexAiFollowUpSuggestion.CreateArguments("gpt-6.2-sol")).ToArray();

        Assert.Contains("--ephemeral", arguments);
        Assert.Contains("--ignore-user-config", arguments);
        Assert.Contains("read-only", arguments);
        Assert.Contains("shell_tool", arguments);
        Assert.Contains("hooks", arguments);
        Assert.Contains("plugins", arguments);
        Assert.Contains("gpt-6.2-sol", arguments);
        Assert.Equal("-", arguments.Last());
        Assert.Throws<ArgumentException>(() => CodexAiFollowUpSuggestion.CreateArguments("model & command"));
    }

    [Fact]
    public void IsolatedInferenceDoesNotSwitchAnAlternateProvider()
    {
        Assert.True(CodexAiFollowUpSuggestion.UsesBuiltInProvider(
            new JObject { ["config"] = new JObject { ["model_provider"] = "openai" } }, null));
        Assert.False(CodexAiFollowUpSuggestion.UsesBuiltInProvider(
            new JObject { ["config"] = new JObject { ["model_provider"] = "custom" } }, null));
        Assert.False(CodexAiFollowUpSuggestion.UsesBuiltInProvider(
            new JObject { ["config"] = new JObject { ["openai_base_url"] = "https://other.example" } }, null));
        Assert.False(CodexAiFollowUpSuggestion.UsesBuiltInProvider(
            new JObject { ["config"] = new JObject() }, "custom"));
        Assert.False(CodexAiFollowUpSuggestion.UsesBuiltInProvider(null, null));
    }

    [Fact]
    public void ResponseIsPlainBoundedText()
    {
        Assert.Equal("Prüfe Phase 4.", CodexAiFollowUpSuggestion.NormalizeResponse("  Prüfe\nPhase 4.  "));
        Assert.Null(CodexAiFollowUpSuggestion.NormalizeResponse(new string('a', 321)));
        Assert.Null(CodexAiFollowUpSuggestion.NormalizeResponse(""));
    }
}
