using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexVsix.Services;

internal sealed class CodexQueuedFollowUpSendLocks
{
    private const int RecentSentLimit = 1024;
    private readonly object _sync = new();
    private readonly Dictionary<string, (Guid Owner, string MessageId, string LockId)> _active = new(StringComparer.Ordinal);
    private readonly HashSet<(string ConversationId, string MessageId)> _sent = new();
    private readonly Queue<(string ConversationId, string MessageId)> _sentOrder = new();

    public (bool Acquired, bool AlreadySent) Acquire(Guid owner, string conversationId, string messageId, string lockId)
    {
        if (string.IsNullOrWhiteSpace(conversationId) || string.IsNullOrWhiteSpace(messageId)
            || string.IsNullOrWhiteSpace(lockId)) return (false, false);

        lock (_sync)
        {
            if (_sent.Contains((conversationId, messageId))) return (false, true);
            if (_active.ContainsKey(conversationId)) return (false, false);

            _active.Add(conversationId, (owner, messageId, lockId));
            return (true, false);
        }
    }

    public bool Release(Guid owner, string conversationId, string messageId, string lockId, bool sent)
    {
        lock (_sync)
        {
            if (!_active.TryGetValue(conversationId, out var current)
                || current != (owner, messageId, lockId)) return false;

            if (sent)
            {
                var key = (conversationId, messageId);
                if (_sent.Add(key)) _sentOrder.Enqueue(key);
                while (_sentOrder.Count > RecentSentLimit) _sent.Remove(_sentOrder.Dequeue());
            }
            _active.Remove(conversationId);
            return true;
        }
    }

    public void ReleaseOwner(Guid owner)
    {
        lock (_sync)
        {
            foreach (var conversationId in _active.Where(pair => pair.Value.Owner == owner).Select(pair => pair.Key).ToArray())
                _active.Remove(conversationId);
        }
    }
}
