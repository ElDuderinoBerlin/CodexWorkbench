using System;
using System.IO;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class PendingRefreshTests
{
    [Fact]
    public void CombinesChangesAndKeepsTheLastOne()
    {
        var refresh = new PendingRefresh();
        Assert.True(refresh.Add());
        Assert.False(refresh.Add());
        refresh.Begin();
        Assert.False(refresh.Add());
        Assert.True(refresh.Continue());
        refresh.Begin();
        Assert.False(refresh.Continue());
        Assert.True(refresh.Add());
    }

    [Fact]
    public void RemembersTheFirstPromptOfASessionOnceItExists()
    {
        var file = Path.Combine(Path.GetTempPath(), "CodexVsix-" + Guid.NewGuid().ToString("N") + ".jsonl");
        try
        {
            Assert.Equal(string.Empty, CodexProcessService.TryReadThreadTitleFromSession(file));
            File.WriteAllText(file, "{\"type\":\"session_meta\",\"payload\":{}}\n");
            Assert.Equal(string.Empty, CodexProcessService.TryReadThreadTitleFromSession(file));
            File.AppendAllText(file, "{\"type\":\"event_msg\",\"payload\":{\"type\":\"user_message\",\"message\":\"First prompt\"}}\n");
            Assert.Equal("First prompt", CodexProcessService.TryReadThreadTitleFromSession(file));
            File.Delete(file);
            Assert.Equal("First prompt", CodexProcessService.TryReadThreadTitleFromSession(file));
        }
        finally { File.Delete(file); }
    }
}
