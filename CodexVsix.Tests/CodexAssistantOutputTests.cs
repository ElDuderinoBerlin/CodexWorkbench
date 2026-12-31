using System.Collections.Generic;
using System.Text;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexAssistantOutputTests
{
    private readonly StringBuilder _answer = new();
    private readonly List<string> _progress = new();
    private readonly CodexAssistantOutput _output;

    public CodexAssistantOutputTests()
    {
        _output = new CodexAssistantOutput(text => _answer.Append(text), _progress.Add);
    }

    [Fact]
    public void ProgressIsTransientAndFinalAnswerStreamsOnceWithWhitespaceIntact()
    {
        for (var i = 0; i < 32; i++)
        {
            var id = "step-" + i;
            _output.Start(id, "commentary");
            _output.Append(id, "Step ");
            _output.Append(id, i + ".");
            _output.Complete(id, null, null);
            Assert.Equal("Step " + i + ".", _progress[i]);
        }

        Assert.Empty(_answer.ToString());
        var paragraph = new string('x', 18000);
        _output.Start("answer", "final_answer");
        _output.Append("answer", "##");
        _output.Append("answer", " ");
        _output.Append("answer", "Result");
        _output.Append("answer", "\n\n");
        Assert.Equal("## Result\n\n", _answer.ToString());
        _output.Append("answer", paragraph);
        var result = "## Result\n\n" + paragraph;
        _output.Complete("answer", "final_answer", result);
        _output.LegacyAnswer(result);
        _output.Finish();

        Assert.Equal(result, _answer.ToString());
        Assert.Equal(32, _progress.Count);
    }

    [Fact]
    public void CompletionCanIdentifyProgressAfterUnclassifiedDeltas()
    {
        _output.Append("step", "Checking");
        _output.Append("answer", "Done");
        _output.Complete("step", "commentary", "Checking files.");
        _output.Complete("other", "commentary", "Testing.");
        _output.LegacyAnswer("Done");
        _output.Complete("answer", "final_answer", "Done");
        _output.Finish();

        Assert.Equal(new[] { "Checking files.", "Testing." }, _progress);
        Assert.Equal("Done", _answer.ToString());
    }

    [Fact]
    public void OlderServersKeepSeparateMessagesAndUnfinishedText()
    {
        _output.Complete(null, null, "First.");
        _output.Append("next", "Sec");
        _output.Append("next", "ond.");
        _output.Finish();
        Assert.Equal("First.\n\nSecond.", _answer.ToString());
    }

    [Fact]
    public void CommentaryDoesNotSuppressLegacyAnswer()
    {
        _output.Complete("step", "commentary", "Checking.");
        _output.LegacyAnswer("Finished.");
        _output.Finish();
        Assert.Equal("Finished.", _answer.ToString());
    }
}
