const labels = {
    de: ['Codex-Nutzung', 'Verbrauch anzeigen', 'Schließen', 'verbraucht', 'Limit erreicht', 'Zurücksetzung', 'Wochenlimit', 'Limit', 'Aktualisieren', 'Für eine neue Aufgabe kannst du einen neuen Chat starten.', 'Nutzung', 'Keine aktuellen Limitdaten verfügbar.'],
    en: ['Codex usage', 'View usage', 'Close', 'used', 'Limit reached', 'Resets', 'Weekly limit', 'Limit', 'Refresh', 'Start a new chat when switching to a new task.', 'Usage', 'No current limit data available.'],
    fr: ['Utilisation de Codex', 'Voir la consommation', 'Fermer', 'utilisé', 'Limite atteinte', 'Réinitialisation', 'Limite hebdomadaire', 'Limite', 'Actualiser', 'Ouvrez une nouvelle discussion pour une nouvelle tâche.', 'Utilisation', 'Aucune donnée de limite disponible.'],
    es: ['Uso de Codex', 'Ver uso', 'Cerrar', 'utilizado', 'Límite alcanzado', 'Se restablece', 'Límite semanal', 'Límite', 'Actualizar', 'Inicia un chat nuevo al cambiar de tarea.', 'Uso', 'No hay datos de límites disponibles.'],
    pt: ['Uso do Codex', 'Ver uso', 'Fechar', 'utilizado', 'Limite atingido', 'Redefinição', 'Limite semanal', 'Limite', 'Atualizar', 'Inicie uma nova conversa ao mudar de tarefa.', 'Uso', 'Não há dados de limites disponíveis.']
};

export function usageWindows(response, model, now = Date.now()) {
    const limits = response?.rateLimitsByLimitId ?? {};
    const main = limits.codex ?? response?.rateLimits;
    const selected = Object.values(limits).find(item => model && item?.normalModelSlug === model);
    const windows = [];
    for (const snapshot of new Set([main, selected])) {
        if (!snapshot) continue;
        for (const key of ['primary', 'secondary']) {
            const window = snapshot[key];
            if (!Number.isFinite(window?.usedPercent) || window.usedPercent < 0) continue;
            const reset = Number.isFinite(window.resetsAt) && window.resetsAt > 0 && window.resetsAt <= 8640000000000
                ? window.resetsAt * 1000 : null;
            if (reset && reset <= now) continue;
            const id = snapshot.limitId ?? 'codex';
            windows.push({
                id: [id, key, reset].join(':'),
                name: id === 'codex' ? '' : snapshot.limitName ?? id,
                minutes: Number.isFinite(window.windowDurationMins) ? window.windowDurationMins : null,
                percent: Math.min(100, window.usedPercent),
                reset
            });
        }
    }
    return windows;
}

export function usageWarning(windows, dismissed) {
    return windows.filter(item => item.percent >= 90 && !dismissed.has(item.id + ':' + (item.percent >= 100)))
        .sort((a, b) => b.percent - a.percent)[0];
}

function useAccountLimits(React, request) {
    const [response, setResponse] = React.useState(null);
    const [revision, refresh] = React.useReducer(value => value + 1, 0);
    React.useEffect(() => {
        const controller = new AbortController();
        const onMessage = ({ detail }) => {
            if (detail?.type !== 'mcp-notification') return;
            if (detail.method === 'account/updated') {
                setResponse(null);
                refresh();
            } else if (detail.method === 'account/rateLimits/updated') {
                controller.abort();
                setResponse(previous => {
                    if (detail.params?.rateLimitsByLimitId) return detail.params;
                    const snapshot = detail.params?.rateLimits;
                    if (!snapshot?.limitId) return detail.params;
                    const limits = { ...previous?.rateLimitsByLimitId, [snapshot.limitId]: snapshot };
                    return { rateLimits: limits.codex ?? previous?.rateLimits, rateLimitsByLimitId: limits };
                });
            }
        };
        window.addEventListener('codex-host-message', onMessage);
        request('send-cli-request-for-host', {
            params: { hostId: 'local', method: 'account/rateLimits/read', params: {} },
            signal: controller.signal
        }).then(result => {
            if (!controller.signal.aborted) setResponse(result);
        }).catch(() => {
            if (!controller.signal.aborted) setResponse(null);
        });
        return () => {
            controller.abort();
            window.removeEventListener('codex-host-message', onMessage);
        };
    }, [request, revision]);
    return [response, refresh];
}

export function useWorkbenchLimits(React, request, intl, model, formatWindow) {
    const h = React.createElement;
    const [response, refresh] = useAccountLimits(React, request);
    const [dismissed, setDismissed] = React.useState(new Set());
    const dialog = React.useRef(null);
    const tip = React.useRef(null);
    const [anchor, setAnchor] = React.useState(false);
    const [, tick] = React.useReducer(value => value + 1, 0);
    const hideTip = () => setAnchor(false);
    const showTip = event => setAnchor(event.currentTarget);
    const windows = usageWindows(response, model);
    const nextReset = Math.min(...windows.map(item => item.reset ?? Infinity));
    React.useEffect(() => {
        if (!Number.isFinite(nextReset)) return;
        const timer = setTimeout(refresh, Math.min(2147483647, Math.max(1000, nextReset - Date.now() + 1000)));
        return () => clearTimeout(timer);
    }, [nextReset, refresh]);
    const locale = intl.locale || 'en';
    const [title, view, close, used, reached, resets, weekly, limit, reload, hint, usage, unavailable] =
        labels[locale.toLowerCase().split(/[-_]/)[0]] ?? labels.en;
    const percent = item => intl.formatNumber(item.percent / 100, { style: 'percent', maximumFractionDigits: 1 });
    const name = item => [item.name, item.minutes === 10080 ? weekly :
        item.minutes ? formatWindow(item.minutes, intl, { withColon: false }) : limit].filter(Boolean).join(' · ');
    const resetText = item => {
        if (!item.reset) return '';
        const date = new Date(item.reset);
        const options = { timeStyle: 'short' };
        const now = new Date();
        if (date.toDateString() !== now.toDateString()) options.dateStyle = 'medium';
        const minutes = Math.ceil((item.reset - now.getTime()) / 60000);
        const unit = (value, name) => intl.formatNumber(value, { style: 'unit', unit: name, unitDisplay: 'short' });
        const duration = minutes >= 1440
            ? [unit(Math.floor(minutes / 1440), 'day'), unit(Math.floor(minutes / 60) % 24, 'hour')]
            : [minutes >= 60 && unit(Math.floor(minutes / 60), 'hour'), unit(minutes % 60, 'minute')];
        const remaining = new Intl.RelativeTimeFormat(locale, { numeric: 'always' });
        const firstUnit = minutes >= 1440 ? 'day' : minutes >= 60 ? 'hour' : 'minute';
        const firstValue = minutes >= 1440 ? Math.floor(minutes / 1440) : minutes >= 60 ? Math.floor(minutes / 60) : minutes;
        const prefix = remaining.formatToParts(firstValue, firstUnit)[0];
        const relative = prefix.type === 'literal' ? prefix.value : '';
        return resets + ' ' + date.toLocaleString(locale, options) + ' · ' + relative + duration.filter(Boolean).join(' ');
    };
    React.useEffect(() => {
        if (!anchor || !tip.current) return;
        const bounds = anchor.getBoundingClientRect();
        const popup = tip.current;
        const left = Math.max(8, Math.min(bounds.right - popup.offsetWidth, window.innerWidth - popup.offsetWidth - 8));
        const above = bounds.top - popup.offsetHeight - 8;
        const below = bounds.bottom + 8;
        popup.style.left = left + 'px';
        popup.style.top = (above < 8 && below + popup.offsetHeight <= window.innerHeight - 8
            ? below : Math.max(8, above)) + 'px';
        const timer = setTimeout(tick, 60000);
        window.addEventListener('scroll', hideTip, true);
        window.addEventListener('resize', hideTip);
        return () => {
            clearTimeout(timer);
            window.removeEventListener('scroll', hideTip, true);
            window.removeEventListener('resize', hideTip);
        };
    });
    const warning = usageWarning(windows, dismissed);
    const largest = windows.reduce((a, b) => !a || b.percent > a.percent ? b : a, null);
    const buttonText = largest ? percent(largest) : usage;
    const open = () => {
        hideTip();
        dialog.current?.showModal();
    };
    const dismiss = () => setDismissed(previous => new Set([...previous, warning.id + ':' + (warning.percent >= 100)]));
    const banner = warning && h('div', { className: 'cw-limit-banner', role: 'status' },
        h('span', null, h('strong', null, name(warning) + ' · ' + (warning.percent >= 100 ? reached : percent(warning) + ' ' + used)),
            warning.reset && h('span', null, ' · ' + resetText(warning))),
        h('button', { type: 'button', onClick: open }, view),
        h('button', { type: 'button', 'aria-label': close, onClick: dismiss }, '×'));
    const plan = response?.rateLimitsByLimitId?.codex?.planType ?? response?.rateLimits?.planType;
    const button = h(React.Fragment, null,
        h('button', { type: 'button', className: largest?.percent >= 90 ? 'cw-limit-button high' : 'cw-limit-button',
            title: largest ? undefined : view,
            'aria-label': [view, ...windows.map(item => [name(item), percent(item) + ' ' + used, resetText(item)]
                .filter(Boolean).join(' · '))].join(' · '),
            onMouseEnter: showTip, onMouseLeave: hideTip, onFocus: showTip, onBlur: hideTip,
            onKeyDown: event => { if (event.key === 'Escape') hideTip(); },
            'aria-haspopup': 'dialog', onClick: open }, buttonText),
        anchor && largest ? h('div', { ref: tip, className: 'cw-limit-tip', role: 'tooltip' },
            windows.map(item => h('div', { key: item.id },
                h('header', null, name(item), h('strong', null, percent(item) + ' ' + used)),
                item.reset && h('div', { className: 'cw-limit-reset' }, resetText(item))))) : null,
        h('dialog', { ref: dialog, className: 'cw-limit-dialog', 'aria-label': title,
            onClick: event => { if (event.target === dialog.current) dialog.current.close(); } },
            h('div', null,
                h('header', null, h('strong', null, title), h('button', { type: 'button', 'aria-label': close,
                    onClick: () => dialog.current.close() }, '×')),
                typeof plan === 'string' && plan && plan !== 'unknown' &&
                    h('p', null, 'ChatGPT ' + plan.charAt(0).toUpperCase() + plan.slice(1)),
                windows.map(item => h('section', { key: item.id },
                    h('header', null, name(item), h('strong', null, percent(item) + ' ' + used)),
                    h('progress', { max: 100, value: item.percent, 'aria-label': name(item), className: item.percent >= 90 ? 'high' : '' }),
                    item.reset && h('p', null, resetText(item)))),
                h('p', null, largest ? hint : unavailable),
                h('button', { type: 'button', onClick: refresh }, reload))));
    return { banner, button };
}
