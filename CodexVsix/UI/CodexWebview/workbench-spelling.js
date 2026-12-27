// The native menu supplies the clipboard actions. Keep a range only for the clicked word.
(function () {
    'use strict';
    const selector = '[contenteditable="true"].ProseMirror';
    let target;

    function configure() {
        for (const editor of document.querySelectorAll(selector)) {
            if (!editor.spellcheck) editor.spellcheck = true;
            if (editor.lang !== document.documentElement.lang) editor.lang = document.documentElement.lang;
        }
    }
    new MutationObserver(configure).observe(document.documentElement, {
        subtree: true, childList: true, attributes: true, attributeFilter: ['lang', 'spellcheck']
    });
    configure();

    function wordAt(text, offset) {
        for (const match of text.matchAll(/[\p{L}\p{M}]+(?:['’][\p{L}\p{M}]+)*/gu)) {
            const start = match.index;
            const end = start + match[0].length;
            if (offset < start || offset > end) continue;
            const word = match[0];
            // Leave file names, commands, identifiers and product names to the editor.
            if (word.length > 80 || /\p{Ll}\p{Lu}/u.test(word) ||
                /[\d_@/#\\]/.test(text[start - 1] || '') || /[\d_@/\\]/.test(text[end] || '') ||
                (text[end] === '.' && /\p{L}/u.test(text[end + 1] || ''))) return null;
            return { start, end, word };
        }
        return null;
    }

    document.addEventListener('contextmenu', event => {
        target = null;
        const editor = event.target.closest(selector);
        if (!editor) return;
        const selection = document.getSelection();
        if (!selection.isCollapsed) return;
        const range = event.detail === 0 && !event.clientX && !event.clientY
            ? selection.rangeCount && selection.getRangeAt(0)
            : document.caretRangeFromPoint(event.clientX, event.clientY);
        const node = range?.startContainer;
        if (node?.nodeType !== Node.TEXT_NODE || !editor.contains(node)) return;
        const match = wordAt(node.data, range.startOffset);
        if (match) target = { editor, node, text: node.data, ...match };
    }, true);

    window.workbenchSpelling = {
        word: () => target?.word ?? null,
        replace(word, suggestion) {
            const current = target;
            target = null;
            if (!current || current.word !== word || !current.editor.isConnected ||
                !current.editor.contains(current.node) || current.node.data !== current.text) return false;
            current.editor.focus();
            const range = document.createRange();
            range.setStart(current.node, current.start);
            range.setEnd(current.node, current.end);
            const selection = document.getSelection();
            selection.removeAllRanges();
            selection.addRange(range);
            // Use the editor's undoable input path, including ProseMirror's draft updates.
            return document.execCommand('insertText', false, suggestion);
        }
    };
})();
