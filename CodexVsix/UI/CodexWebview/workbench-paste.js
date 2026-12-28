// A large paste belongs to the draft. Keep its text with the attachment so it
// also survives queue persistence and can be sent without filesystem access.
(function () {
    'use strict';
    const prefix = 'workbench-paste:';
    const isPaste = file => typeof file?.workbenchPastedText === 'string';

    function create(text, label) {
        const path = prefix + crypto.randomUUID() + '/pasted-text.txt';
        return { label, path, fsPath: path, workbenchPastedText: text };
    }

    function files(attachments = []) {
        return attachments.filter(file => !isPaste(file));
    }

    function prepare(context) {
        const pastes = (context.fileAttachments ?? []).filter(isPaste);
        if (!pastes.length) return context;
        const parts = pastes.map(file => file.workbenchPastedText);
        if (context.prompt.trim()) parts.push(context.prompt);
        return { ...context, fileAttachments: files(context.fileAttachments), prompt: parts.join('\n\n') };
    }

    function preview(file) {
        if (!isPaste(file)) return false;
        const dialog = document.createElement('dialog');
        dialog.style.cssText = 'background:var(--vscode-editor-background);color:var(--vscode-editor-foreground);border:1px solid var(--vscode-panel-border);border-radius:12px;padding:16px;width:min(90vw,720px);max-height:80vh';
        dialog.setAttribute('aria-label', file.label);
        const text = document.createElement('pre');
        text.style.cssText = 'white-space:pre-wrap;overflow-wrap:anywhere;overflow:auto;max-height:60vh;user-select:text';
        text.textContent = file.workbenchPastedText;
        const close = document.createElement('button');
        close.textContent = window.claudeText?.close || 'OK';
        close.onclick = () => dialog.close();
        dialog.append(text, close);
        dialog.onclose = () => dialog.remove();
        document.body.append(dialog);
        dialog.showModal();
        return true;
    }

    // These are temporary conditions. Keep the draft and show the existing localized status inline.
    const waiting = reason => ['file-uploads', 'image-uploads', 'loading-local-config'].includes(reason);
    window.workbenchPaste = { create, prepare, files, preview, waiting, isPath: path => path?.startsWith(prefix) };
})();
