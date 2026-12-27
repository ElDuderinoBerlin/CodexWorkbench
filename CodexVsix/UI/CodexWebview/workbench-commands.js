// Handle local commands before the composer adds files, IDE context or permission prompts.
(function () {
    'use strict';
    let enterBehavior = 'enter';
    window.addEventListener('codex-host-message', event => {
        if (event.detail?.type === 'composer-enter-behavior') enterBehavior = event.detail.value;
    });

    function showMessage(text) {
        const dialog = document.createElement('dialog');
        dialog.style.cssText = 'background:var(--vscode-editor-background);color:var(--vscode-editor-foreground);border:1px solid var(--vscode-panel-border);border-radius:12px;padding:20px;max-width:90%;white-space:pre-wrap;line-height:1.75';
        dialog.textContent = text;
        const close = document.createElement('button');
        close.style.cssText = 'display:block;margin:16px 0 0 auto;padding:4px 16px';
        close.textContent = window.claudeText?.close || 'OK';
        close.onclick = () => dialog.close();
        dialog.append(close);
        dialog.onclose = () => dialog.remove();
        document.body.append(dialog);
        dialog.showModal();
    }
    window.addEventListener('codex-host-message', event => {
        if (event.detail?.type === 'workbench-command-message') showMessage(event.detail.text);
    });

    function submit(event, editor) {
        if (!editor || editor.querySelectorAll('p').length > 1) return;
        const text = editor.innerText.trim();
        const match = /^\/(clear|new|reset|compact|help|history|rename|stop|usage|status|settings|config|model|effort)(?:[ \t]+([^\r\n]+))?$/i.exec(text);
        if (!match) return;
        const command = match[1].toLowerCase();
        const value = match[2];
        if (command === 'rename' && !value) return;
        if (value && !['rename', 'model', 'effort'].includes(command)) return;
        if (!window.claudeText && ['usage', 'status', 'config', 'model', 'effort'].includes(command)) return;

        event.preventDefault();
        event.stopImmediatePropagation();
        if (['clear', 'new', 'reset'].includes(command)) {
            // Use the composer's discard path so file chips and queued uploads are cleared too.
            editor.closest('.rounded-3xl')?.querySelector('[data-codex-clear-draft]')?.click();
        }
        editor.focus();
        const selection = document.getSelection();
        selection.selectAllChildren(editor);
        document.execCommand('delete');
        if (command === 'history') {
            window.dispatchEvent(new CustomEvent('open-recent-tasks-menu', { cancelable: true }));
        } else {
            window.acquireVsCodeApi().postMessage({ type: 'workbench-command', command, value });
        }
    }

    const selector = '[contenteditable="true"].ProseMirror';
    window.addEventListener('keydown', event => {
        if (event.key !== 'Enter' || event.isComposing || event.shiftKey || event.altKey || event.repeat) return;
        if (enterBehavior === 'ctrlEnter' && !event.ctrlKey && !event.metaKey) return;
        submit(event, event.target.closest(selector));
    }, true);
    window.addEventListener('click', event => {
        const send = event.target.closest('button.size-token-button-composer');
        if (!send || send.disabled || send.querySelector('rect')) return;
        submit(event, send.closest('.rounded-3xl')?.querySelector(selector));
    }, true);
})();
