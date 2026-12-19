using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace CodexVsix.Services;

internal sealed class CodexQueuedFollowUpSendLocks : IDisposable
{
    private const int RecentSentLimit = 1024;
    private readonly object _sync = new();
    private readonly string _directory;
    private readonly Dictionary<string, (Guid Owner, string MessageId, string LockId, FileStream Handle, string SentPath)> _active = new(StringComparer.Ordinal);

    public CodexQueuedFollowUpSendLocks() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexVsix", "queued-send-locks")) { }

    internal CodexQueuedFollowUpSendLocks(string directory) => _directory = directory;

    public (bool Acquired, bool AlreadySent) Acquire(Guid owner, string conversationId, string messageId, string lockId)
    {
        if (string.IsNullOrWhiteSpace(conversationId) || string.IsNullOrWhiteSpace(messageId)
            || string.IsNullOrWhiteSpace(lockId)) return (false, false);

        lock (_sync)
        {
            if (_active.ContainsKey(conversationId)) return (false, false);
            Directory.CreateDirectory(_directory);
            using var hash = SHA256.Create();
            var name = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(conversationId))).Replace("-", "");
            var path = Path.Combine(_directory, name);
            FileStream handle;
            try { handle = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return (false, false); }

            var retained = false;
            try
            {
                var sentPath = path + ".json";
                if (ReadSent(sentPath).Contains(messageId, StringComparer.Ordinal)) return (false, true);
                _active.Add(conversationId, (owner, messageId, lockId, handle, sentPath));
                retained = true;
                return (true, false);
            }
            finally
            {
                if (!retained) handle.Dispose();
            }
        }
    }

    public bool Release(Guid owner, string conversationId, string messageId, string lockId, bool sent)
    {
        lock (_sync)
        {
            if (!_active.TryGetValue(conversationId, out var current)
                || (current.Owner, current.MessageId, current.LockId) != (owner, messageId, lockId)) return false;

            if (sent)
            {
                var ids = ReadSent(current.SentPath);
                ids.RemoveAll(id => string.Equals(id, messageId, StringComparison.Ordinal));
                ids.Add(messageId);
                if (ids.Count > RecentSentLimit) ids.RemoveRange(0, ids.Count - RecentSentLimit);
                WriteSent(current.SentPath, ids);
            }
            _active.Remove(conversationId);
            current.Handle.Dispose();
            return true;
        }
    }

    private static List<string> ReadSent(string path) => File.Exists(path)
        ? JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid sent-message state.")
        : new List<string>();

    private static void WriteSent(string path, List<string> ids)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonConvert.SerializeObject(ids));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { File.Delete(temporary); }
    }

    public void ReleaseOwner(Guid owner)
    {
        lock (_sync)
        {
            foreach (var conversationId in _active.Where(pair => pair.Value.Owner == owner).Select(pair => pair.Key).ToArray())
            {
                _active[conversationId].Handle.Dispose();
                _active.Remove(conversationId);
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            foreach (var entry in _active.Values) entry.Handle.Dispose();
            _active.Clear();
        }
    }
}
