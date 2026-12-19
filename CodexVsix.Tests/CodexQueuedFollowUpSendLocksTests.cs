using System;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexQueuedFollowUpSendLocksTests
{
    [Fact]
    public void QueuedMessagesAreSentInOrderAndCannotBeSentAgainByAnotherView()
    {
        var locks = new CodexQueuedFollowUpSendLocks();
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
        var locks = new CodexQueuedFollowUpSendLocks();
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
