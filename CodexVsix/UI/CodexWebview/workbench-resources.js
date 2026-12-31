// Aggregate only Workbench worker jobs. One lightweight strip follows the
// active composer or the resource settings, including after chat navigation.
(function () {
    'use strict';
    let enabled = false;
    let timer = 0;
    let sample;
    const strip = document.createElement('div');
    strip.id = 'workbench-resources';
    strip.style.cssText = 'display:flex;flex-wrap:wrap;justify-content:flex-end;align-items:center;gap:2px 12px;padding:3px 8px;min-width:0;font:11px/1.45 var(--vscode-font-family,system-ui);font-variant-numeric:tabular-nums;color:var(--vscode-descriptionForeground,currentColor)';
    const labels = {
        en: ['.NET hosts', 'Builds', 'Queued', 'Codex and Claude workers and their child processes across Visual Studio windows. RAM is the sum of working sets.'],
        de: ['.NET-Hosts', 'Builds', 'Wartend', 'Codex- und Claude-Worker und ihre Kindprozesse in allen Visual-Studio-Fenstern. RAM ist die Summe der Arbeitssätze.'],
        fr: ['Hôtes .NET', 'Compilations', 'En attente', 'Processus Codex et Claude et leurs enfants dans toutes les fenêtres Visual Studio. RAM totale des jeux de travail.'],
        es: ['Hosts .NET', 'Compilaciones', 'En cola', 'Procesos de Codex y Claude y sus procesos secundarios en todas las ventanas de Visual Studio. RAM total de los conjuntos de trabajo.'],
        pt: ['Hosts .NET', 'Compilações', 'Na fila', 'Processos do Codex e do Claude e seus processos filhos nas janelas do Visual Studio. RAM total dos conjuntos de trabalho.']
    };
    const cells = Array.from({ length: 6 }, () => strip.appendChild(document.createElement('span')));
    function post(type) {
        try { window.acquireVsCodeApi().postMessage({ type }); } catch { /* WebView not ready */ }
    }
    function render() {
        const lang = (document.documentElement.lang || navigator.language || 'en').toLowerCase().split('-')[0];
        const [hosts, builds, waiting, help] = labels[lang] || labels.en;
        const data = sample?.unavailable ? {} : sample || {};
        const cpu = typeof data.cpu === 'number' ? data.cpu.toLocaleString(lang, { maximumFractionDigits: 1 }) + '%' : '–';
        const memory = data.memory == null ? '–' : (data.memory < 1024 ? data.memory + ' MiB'
            : (data.memory / 1024).toLocaleString(lang, { maximumFractionDigits: 1 }) + ' GiB');
        const text = [hosts + ' ' + (data.hosts ?? '–'), 'CPU ' + cpu, 'RAM ' + memory,
            builds + ' ' + (data.running ?? '–'), waiting + ' ' + (data.waiting ?? '–')];
        const tests = { en: 'UI tests', de: 'UI-Tests', fr: 'Tests UI', es: 'Pruebas UI', pt: 'Testes UI' };
        const showTests = !!(data.uiRunning || data.uiWaiting);
        cells[5].hidden = !showTests;
        text.push(showTests ? (tests[lang] || tests.en) + ' ' + (data.uiRunning ?? 0) +
            (data.uiWaiting ? ' · ' + waiting + ' ' + data.uiWaiting : '') : '');
        cells.forEach((cell, index) => {
            if (cell.textContent !== text[index]) cell.textContent = text[index];
        });
        strip.title = help;
    }
    function tick() {
        window.clearTimeout(timer);
        timer = 0;
        if (!enabled || document.hidden) { strip.remove(); return; }
        const settings = document.getElementById('workbench-resource-monitor');
        const composer = document.querySelector('[contenteditable="true"].ProseMirror')?.closest('.rounded-3xl');
        const anchor = settings?.parentElement || composer;
        if (anchor?.parentElement) {
            if (strip.previousElementSibling !== anchor) anchor.after(strip);
            if (strip.getClientRects().length) post('workbench-resource-request');
        } else strip.remove();
        timer = window.setTimeout(tick, 5000);
    }
    function refresh() {
        if (!document.hidden) post('resource-settings-request');
        if (document.hidden || !timer) tick();
    }
    window.addEventListener('codex-host-message', event => {
        const message = event.detail;
        if (message?.type === 'resource-settings-state') {
            enabled = message.monitor === true;
            if (enabled) render();
            tick();
        } else if (message?.type === 'workbench-resource-sample') {
            if (!message.enabled) { enabled = false; tick(); return; }
            if (!enabled) return;
            sample = message;
            render();
        }
    });
    document.addEventListener('visibilitychange', refresh);
    window.addEventListener('focus', refresh);
    window.addEventListener('pageshow', refresh);
    window.addEventListener('pagehide', () => { window.clearTimeout(timer); timer = 0; });
    refresh();
})();
