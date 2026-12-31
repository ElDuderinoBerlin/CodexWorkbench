using System;
using System.Collections.Generic;
using System.Text;

namespace CodexVsix.Services;

// One instance per classic chat turn. The WebView receives the original items directly.
internal sealed class CodexAssistantOutput
{
    private readonly Action<string> _answer;
    private readonly Action<string> _progress;
    private readonly Dictionary<string, Message> _items = new(StringComparer.Ordinal);
    private bool _hasAnswer;
    private string? _legacyAnswer;

    public CodexAssistantOutput(Action<string> answer, Action<string> progress)
    {
        _answer = answer;
        _progress = progress;
    }

    internal static bool IsCommentary(string? phase) =>
        string.Equals(phase, "commentary", StringComparison.OrdinalIgnoreCase);

    public void Start(string? id, string? phase) => Item(id).Phase = phase;

    public void Append(string? id, string? delta)
    {
        if (string.IsNullOrEmpty(delta)) return;
        var item = Item(id);
        if (item.Phase == "final_answer")
        {
            Write(item, delta!);
            return;
        }

        // Some servers identify commentary only on completion. Keep those deltas
        // out of the append-only answer until the item is classified.
        (item.Pending ??= new StringBuilder()).Append(delta);
    }

    public void Complete(string? id, string? phase, string? text)
    {
        var item = Item(id);
        _items.Remove(id ?? string.Empty);
        if (item.Streamed) return;
        if (string.IsNullOrEmpty(text)) text = item.Pending?.ToString();
        if (string.IsNullOrWhiteSpace(text)) return;

        if (IsCommentary(phase ?? item.Phase))
            _progress(text!);
        else
            Write(item, text!);
    }

    public void Finish()
    {
        // Older servers can end the turn without sending item/completed.
        foreach (var id in new List<string>(_items.Keys)) Complete(id, null, null);
        if (!_hasAnswer && _legacyAnswer != null) _answer(_legacyAnswer);
    }

    public void LegacyAnswer(string? text)
    {
        // Legacy events can precede item/completed for the very same answer.
        if (!_hasAnswer && !string.IsNullOrWhiteSpace(text)) _legacyAnswer = text;
    }

    private Message Item(string? id)
    {
        var key = id ?? string.Empty;
        if (!_items.TryGetValue(key, out var item)) _items[key] = item = new Message();
        return item;
    }

    private void Write(Message item, string text)
    {
        if (_hasAnswer && !item.Streamed) _answer("\n\n");
        _hasAnswer = item.Streamed = true;
        _answer(text);
    }

    private sealed class Message
    {
        public string? Phase { get; set; }
        public StringBuilder? Pending { get; set; }
        public bool Streamed { get; set; }
    }
}
