// The webview renders a trailing assistant message separately. Once a tool
// starts, that same message moves back into the list of work entries.
export function groupLiveProgress(entries, assistant, groupWork) {
    if (assistant && assistant.phase !== 'commentary') return null;

    let latest = assistant?.content.trim() ? entries.length : -1;
    for (let i = entries.length - 1; i >= 0; i--) {
        const entry = entries[i];
        if (entry.kind !== 'item' || entry.item.type !== 'assistant-message' ||
            entry.item.phase !== 'commentary' || !entry.item.content.trim()) continue;
        if (latest < 0) {
            latest = i;
            continue;
        }

        // Only fold earlier steps. Keep the current message and its tools
        // visible, including when a user expands and collapses the group.
        if (latest === entries.length) return groupWork(entries);
        const earlier = groupWork(entries.slice(0, latest));
        const current = entries.slice(latest);
        earlier.persistentEntries.push(...current);
        earlier.expandedEntries.push(...current);
        return earlier;
    }
    return null;
}
