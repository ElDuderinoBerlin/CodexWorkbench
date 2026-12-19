using System;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexQueuedFollowUpSendLocksTests
{
    [Fact]
    public void IndependentInstancesShareSendClaimsAndPersistAcknowledgements()
    {
        using var temp = new TemporaryDirectory();
        using var first = new CodexQueuedFollowUpSendLocks(temp.Path);
        using var second = new CodexQueuedFollowUpSendLocks(temp.Path);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Assert.Equal((true, false), first.Acquire(a, "thread", "message", "a"));
        Assert.Equal((false, false), second.Acquire(b, "thread", "message", "b"));
        Assert.True(first.Release(a, "thread", "message", "a", false));
        Assert.Equal((true, false), second.Acquire(b, "thread", "message", "b"));
        Assert.True(second.Release(b, "thread", "message", "b", true));
        using var restarted = new CodexQueuedFollowUpSendLocks(temp.Path);
        Assert.Equal((false, true), restarted.Acquire(a, "thread", "message", "new"));
        Assert.Equal((true, false), restarted.Acquire(a, "thread", "next", "new"));
    }

    [Fact]
    public void QueuedMessagesAreSentInOrderAndCannotBeSentAgainByAnotherView()
    {
        using var temp = new TemporaryDirectory();
        using var locks = new CodexQueuedFollowUpSendLocks(temp.Path);
        var firstView = Guid.NewGuid();
        var secondView = Guid.NewGuid();

        Assert.Equal((true, false), locks.Acquire(firstView, "thread", "first", "lock1"));
        Assert.Equal((false, false), locks.Acquire(secondView, "thread", "second", "lock2"));
        Assert.False(locks.Release(secondView, "thread", "first", "lock1", true));
        Assert.True(locks.Release(firstView, "thread", "first", "lock1", true));
        Assert.Equal((false, true), locks.Acquire(secondView, "thread", "first", "lock3"));
        Assert.Equal((true, false), locks.Acquire(secondView, "thread", "second", "lock2"));
    }

    [Fact]
    public void FailedSendAndClosedViewAllowRetryWithoutMarkingMessageSent()
    {
        using var temp = new TemporaryDirectory();
        using var locks = new CodexQueuedFollowUpSendLocks(temp.Path);
        var firstView = Guid.NewGuid();
        var secondView = Guid.NewGuid();

        Assert.True(locks.Acquire(firstView, "thread", "message", "lock1").Acquired);
        Assert.True(locks.Release(firstView, "thread", "message", "lock1", false));
        Assert.True(locks.Acquire(firstView, "thread", "message", "lock2").Acquired);
        locks.ReleaseOwner(firstView);
        Assert.True(locks.Acquire(secondView, "thread", "message", "lock3").Acquired);
        Assert.True(locks.Acquire(firstView, "other-thread", "message", "lock4").Acquired);
        Assert.False(locks.Release(firstView, "thread", "message", "lock2", true));
    }
}
