// Host-owned Visual Studio settings. Kept outside the frozen official bundle.
(function () {
    'use strict';

    const settingId = 'codex-vs-diagnostics-setting';
    const initialRouteNode = document.querySelector('meta[name="initial-route"]');
    let currentRoute = (initialRouteNode && initialRouteNode.getAttribute('content')) || '/';
    let enabled = document.querySelector('meta[name="codex-diagnostic-logging-enabled"]')?.getAttribute('content') === 'true';
    let tooltipsEnabled = document.querySelector('meta[name="codex-tooltips-enabled"]')?.getAttribute('content') !== 'false';
    const suggestionsMeta = document.querySelector('meta[name="codex-follow-up-suggestions-enabled"]');
    let suggestionsEnabled = suggestionsMeta?.getAttribute('content') !== 'false';
    const aiSuggestionsMeta = document.querySelector('meta[name="codex-ai-follow-up-suggestions-enabled"]');
    let aiSuggestionsEnabled = aiSuggestionsMeta?.getAttribute('content') !== 'false';
    let sharedWorkerEnabled = true;
    let mountScheduled = false;
    let observer = null;

    function strings() {
        const language = (document.documentElement.lang || navigator.language || 'en').toLowerCase();
        if (language.startsWith('pt')) {
            return {
                group: 'Visual Studio',
                label: 'Habilitar logs de diagnóstico',
                tooltipLabel: 'Mostrar dicas',
                suggestionsLabel: 'Mostrar sugestões de continuidade',
                sharedWorkerLabel: 'Compartilhar o processo em segundo plano entre instâncias do Visual Studio',
                sharedWorkerDescription: 'Mantém os chats e as permissões separados. Reinicie o Visual Studio para aplicar a alteração.',
                aiSuggestionsLabel: 'Usar IA para sugestões de continuidade',
                aiSuggestionsDescription: 'Gerar sugestões com o modelo Codex selecionado. Usa solicitações adicionais ao modelo.',
                suggestionsDescription: 'Sugerir uma próxima mensagem editável após uma resposta concluída.',
                tooltipDescription: 'Mostrar explicações ao passar o mouse sobre os controles.',
                description: 'Grava diagnósticos técnicos do renderizador e do WebView em arquivos locais rotativos. Desativado por padrão.',
                composerHeadings: ['Editor', 'Composer']
            };
        }
        if (language.startsWith('es')) {
            return {
                group: 'Visual Studio',
                label: 'Habilitar registros de diagnóstico',
                tooltipLabel: 'Mostrar información sobre herramientas',
                suggestionsLabel: 'Mostrar sugerencias de seguimiento',
                sharedWorkerLabel: 'Compartir el proceso en segundo plano entre instancias de Visual Studio',
                sharedWorkerDescription: 'Los chats y los permisos permanecen separados. Reinicia Visual Studio para aplicar el cambio.',
                aiSuggestionsLabel: 'Usar IA para sugerencias de seguimiento',
                aiSuggestionsDescription: 'Generar sugerencias con el modelo Codex seleccionado. Usa solicitudes adicionales al modelo.',
                suggestionsDescription: 'Sugerir un próximo mensaje editable tras completar una respuesta.',
                tooltipDescription: 'Mostrar explicaciones al pasar el cursor sobre los controles.',
                description: 'Guarda diagnósticos técnicos del renderizador y WebView en archivos locales rotativos. Desactivado por defecto.',
                composerHeadings: ['Editor', 'Redactor', 'Composer']
            };
        }
        if (language.startsWith('fr')) {
            return {
                group: 'Visual Studio',
                tooltipLabel: 'Afficher les infobulles',
                suggestionsLabel: 'Afficher les suggestions de suivi',
                sharedWorkerLabel: 'Partager le processus en arrière-plan entre les instances de Visual Studio',
                sharedWorkerDescription: 'Les conversations et les autorisations restent séparées. Redémarrez Visual Studio pour appliquer la modification.',
                aiSuggestionsLabel: 'Utiliser l’IA pour les suggestions de suivi',
                aiSuggestionsDescription: 'Générer des suggestions avec le modèle Codex sélectionné. Utilise des requêtes supplémentaires au modèle.',
                suggestionsDescription: 'Suggérer un prochain message modifiable après une réponse terminée.',
                tooltipDescription: 'Afficher des explications au survol des commandes.',
                label: 'Activer les journaux de diagnostic',
                description: 'Enregistre les diagnostics techniques du moteur de rendu et de WebView dans des fichiers locaux rotatifs. Désactivé par défaut.',
                composerHeadings: ['Éditeur', 'Composer']
            };
        }
        if (language.startsWith('de')) {
            return {
                group: 'Visual Studio',
                tooltipLabel: 'Tooltips anzeigen',
                suggestionsLabel: 'Folgevorschläge anzeigen',
                sharedWorkerLabel: 'Hintergrundprozess zwischen Visual-Studio-Instanzen teilen',
                sharedWorkerDescription: 'Chats und Zugriffsrechte bleiben getrennt. Änderungen gelten nach dem Neustart von Visual Studio.',
                aiSuggestionsLabel: 'KI für Folgevorschläge verwenden',
                aiSuggestionsDescription: 'Vorschläge mit dem ausgewählten Codex-Modell erzeugen. Verwendet zusätzliche Modellanfragen.',
                suggestionsDescription: 'Nach einer abgeschlossenen Antwort einen bearbeitbaren Nachrichtenvorschlag anzeigen.',
                tooltipDescription: 'Erklärungen anzeigen, wenn der Mauszeiger über einem Bedienelement steht.',
                label: 'Diagnoseprotokolle aktivieren',
                description: 'Schreibt technische Renderer- und WebView-Diagnosen in rotierende lokale Dateien. Standardmäßig deaktiviert.',
                composerHeadings: ['Editor', 'Composer']
            };
        }
        return {
            group: 'Visual Studio',
            tooltipLabel: 'Show tooltips',
            suggestionsLabel: 'Show follow-up suggestions',
            sharedWorkerLabel: 'Share background process across Visual Studio instances',
            sharedWorkerDescription: 'Chats and permissions stay separate. Restart Visual Studio to apply changes.',
            aiSuggestionsLabel: 'Use AI for follow-up suggestions',
            aiSuggestionsDescription: 'Generate suggestions with the selected Codex model. Uses additional model requests.',
            suggestionsDescription: 'Suggest an editable next message after a completed response.',
            tooltipDescription: 'Display explanations when hovering over controls.',
            label: 'Enable diagnostic logs',
            description: 'Write renderer and WebView diagnostics to local rotating files. Disabled by default.',
            composerHeadings: ['Composer']
        };
    }

    function post(message) {
        try {
            window.acquireVsCodeApi().postMessage(message);
        } catch {
            // The host bridge may not be available during the first DOM pass.
        }
    }

    function isGeneralSettingsRoute() {
        const normalized = String(currentRoute || '/')
            .split(/[?#]/)[0]
            .replace(/\/+$/, '')
            .toLowerCase();
        return normalized === '/settings'
            || normalized === '/settings/general'
            || normalized === '/settings/general-settings';
    }

    function installStyles() {
        if (document.getElementById('codex-vs-diagnostics-styles')) return;
        const style = document.createElement('style');
        style.id = 'codex-vs-diagnostics-styles';
        style.textContent = [
            'html.codex-tooltips-disabled [role="tooltip"]:not(.codex-context-usage-popover) { display:none !important; }',
            '#codex-vs-diagnostics-setting { display:flex; flex-direction:column; }',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-heading {',
            '  display:flex; min-height:var(--height-toolbar, 40px); align-items:center;',
            '  color:var(--color-token-text-primary, var(--vscode-foreground));',
            '  font-size:var(--text-base, 14px); font-weight:500;',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-group {',
            '  overflow:hidden; border:1px solid var(--color-token-border, var(--vscode-widget-border, rgba(127,127,127,.28)));',
            '  border-radius:8px; background:var(--color-background-panel, var(--color-token-bg-fog, var(--vscode-sideBar-background)));',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row {',
            '  box-sizing:border-box; display:flex; width:100%; min-height:58px; align-items:center;',
            '  justify-content:space-between; gap:20px; border:0; padding:10px 12px;',
            '  color:inherit; background:transparent; cursor:pointer; font:inherit; text-align:start;',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row + .codex-vs-diagnostics-row { border-top:1px solid var(--color-token-border, rgba(127,127,127,.28)); }',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row:hover {',
            '  background:var(--color-token-bg-secondary, var(--vscode-list-hoverBackground, rgba(127,127,127,.12)));',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row:focus-visible {',
            '  outline:2px solid var(--vscode-focusBorder, #007fd4); outline-offset:-2px;',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-copy { display:flex; min-width:0; flex:1; flex-direction:column; gap:3px; }',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-label { color:var(--color-token-text-primary, var(--vscode-foreground)); font-size:13px; font-weight:500; }',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-description { color:var(--color-token-text-tertiary, var(--vscode-descriptionForeground)); font-size:12px; line-height:1.4; }',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-switch {',
            '  position:relative; width:36px; height:20px; flex:0 0 auto; border:1px solid var(--color-token-border, rgba(127,127,127,.4));',
            '  border-radius:999px; background:var(--color-token-bg-tertiary, rgba(127,127,127,.25)); transition:background-color 120ms ease;',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-thumb {',
            '  position:absolute; inset-block-start:2px; inset-inline-start:2px; width:14px; height:14px;',
            '  border-radius:50%; background:var(--color-token-text-secondary, var(--vscode-foreground)); transition:transform 120ms ease;',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row[aria-checked="true"] .codex-vs-diagnostics-switch {',
            '  border-color:var(--vscode-button-background, #0e639c); background:var(--vscode-button-background, #0e639c);',
            '}',
            '#codex-vs-diagnostics-setting .codex-vs-diagnostics-row[aria-checked="true"] .codex-vs-diagnostics-thumb {',
            '  transform:translateX(16px); background:var(--vscode-button-foreground, #fff);',
            '}',
            '@media (prefers-reduced-motion:reduce) { #codex-vs-diagnostics-setting * { transition:none !important; } }'
        ].join('\n');
        (document.head || document.documentElement).appendChild(style);
    }

    function findComposerSection(labels) {
        const candidates = document.querySelectorAll('section div, section h1, section h2, section h3, section h4');
        for (const candidate of candidates) {
            if (!labels.includes((candidate.textContent || '').trim())) continue;
            const section = candidate.closest('section');
            if (section) return section;
        }
        return null;
    }

    function updateSwitch() {
        const row = document.getElementById('codex-vs-diagnostics-toggle');
        if (row) row.setAttribute('aria-checked', enabled ? 'true' : 'false');
        const tooltipRow = document.getElementById('codex-vs-tooltips-toggle');
        if (tooltipRow) tooltipRow.setAttribute('aria-checked', tooltipsEnabled ? 'true' : 'false');
        document.documentElement.classList.toggle('codex-tooltips-disabled', !tooltipsEnabled);
        const suggestionsRow = document.getElementById('codex-vs-follow-up-suggestions-toggle');
        if (suggestionsRow) suggestionsRow.setAttribute('aria-checked', suggestionsEnabled ? 'true' : 'false');
        if (suggestionsMeta && suggestionsMeta.getAttribute('content') !== String(suggestionsEnabled)) {
            suggestionsMeta.setAttribute('content', String(suggestionsEnabled));
            window.dispatchEvent(new Event('codex-follow-up-suggestions-changed'));
        }
        const sharedRow = document.getElementById('codex-vs-shared-worker-toggle');
        if (sharedRow) sharedRow.setAttribute('aria-checked', String(sharedWorkerEnabled));
        const aiRow = document.getElementById('codex-vs-ai-follow-up-suggestions-toggle');
        if (aiRow) aiRow.setAttribute('aria-checked', aiSuggestionsEnabled ? 'true' : 'false');
        if (aiSuggestionsMeta && aiSuggestionsMeta.getAttribute('content') !== String(aiSuggestionsEnabled)) {
            aiSuggestionsMeta.setAttribute('content', String(aiSuggestionsEnabled));
            window.dispatchEvent(new Event('codex-follow-up-suggestions-changed'));
        }
    }

    function removeSetting() {
        document.getElementById(settingId)?.remove();
    }

    function createSwitch(id, labelText, descriptionText, checked, onClick) {
        const row = document.createElement('button');
        row.id = id;
        row.type = 'button';
        row.className = 'codex-vs-diagnostics-row';
        row.setAttribute('role', 'switch');
        row.setAttribute('aria-label', labelText);
        row.setAttribute('aria-checked', checked ? 'true' : 'false');

        const copy = document.createElement('span');
        copy.className = 'codex-vs-diagnostics-copy';
        const label = document.createElement('span');
        label.className = 'codex-vs-diagnostics-label';
        label.textContent = labelText;
        const description = document.createElement('span');
        description.className = 'codex-vs-diagnostics-description';
        description.textContent = descriptionText;
        copy.append(label, description);

        const track = document.createElement('span');
        track.className = 'codex-vs-diagnostics-switch';
        track.setAttribute('aria-hidden', 'true');
        const thumb = document.createElement('span');
        thumb.className = 'codex-vs-diagnostics-thumb';
        track.appendChild(thumb);
        row.append(copy, track);
        row.addEventListener('click', onClick);
        return row;
    }

    function resourceStrings() {
        const lang = (document.documentElement.lang || navigator.language || 'en').toLowerCase().split('-')[0];
        const translations = {
            en: ['Performance and resources', 'Limit background work', 'Applies to Codex and Claude. Restart all Visual Studio instances after changing these settings.',
                'CPU limit (%)', 'Parallel build workers', 'Concurrent UI test runs', 'Use below-normal priority', 'Share the CPU limit across workers',
                'When off, each worker gets its own limit.', 'Could not save this setting.', 'Shared build queue', 'Concurrent build requests', 'Show resource usage in chat', 'Share the UI test limit across solutions', 'When off, each solution gets its own limit and direct VSTest calls run independently.'],
            de: ['Leistung und Ressourcen', 'Hintergrundarbeit begrenzen', 'Gilt für Codex und Claude. Nach Änderungen alle Visual-Studio-Instanzen neu starten.',
                'CPU-Limit (%)', 'Parallele Build-Prozesse', 'Parallele UI-Testläufe', 'Priorität unter Normal verwenden', 'CPU-Limit zwischen Workern teilen',
                'Wenn deaktiviert, hat jeder Worker ein eigenes Limit.', 'Die Einstellung konnte nicht gespeichert werden.', 'Gemeinsame Build-Warteschlange', 'Gleichzeitige Build-Aufträge', 'Ressourcennutzung im Chat anzeigen', 'UI-Testlimit für alle Projektmappen teilen', 'Ausgeschaltet gilt das Limit pro Projektmappe. Direkte VSTest-Aufrufe laufen dann unabhängig.'],
            fr: ['Performances et ressources', 'Limiter les tâches en arrière-plan', 'Pour Codex et Claude. Après modification, redémarrez toutes les instances de Visual Studio.',
                'Limite du processeur (%)', 'Processus de compilation parallèles', 'Tests d’interface simultanés', 'Utiliser une priorité inférieure à la normale', 'Partager la limite du processeur entre les processus',
                'Si désactivé, chaque processus a sa propre limite.', 'Impossible d’enregistrer ce paramètre.', 'File d’attente de compilation partagée', 'Compilations simultanées', 'Afficher les ressources utilisées dans le chat', 'Partager la limite des tests entre les solutions', 'Si désactivé, la limite s’applique par solution et les appels directs à VSTest sont indépendants.'],
            es: ['Rendimiento y recursos', 'Limitar las tareas en segundo plano', 'Se aplica a Codex y Claude. Reinicia todas las instancias de Visual Studio tras hacer cambios.',
                'Límite de CPU (%)', 'Procesos de compilación en paralelo', 'Pruebas de interfaz simultáneas', 'Usar una prioridad inferior a la normal', 'Compartir el límite de CPU entre procesos',
                'Si se desactiva, cada proceso tendrá su propio límite.', 'No se pudo guardar este ajuste.', 'Cola de compilación compartida', 'Compilaciones simultáneas', 'Mostrar uso de recursos en el chat', 'Compartir el límite de pruebas entre soluciones', 'Si se desactiva, el límite se aplica a cada solución y las llamadas directas a VSTest se ejecutan por separado.'],
            pt: ['Desempenho e recursos', 'Limitar tarefas em segundo plano', 'Vale para o Codex e o Claude. Após alterações, reinicie todas as instâncias do Visual Studio.',
                'Limite de CPU (%)', 'Processos de compilação em paralelo', 'Testes de interface simultâneos', 'Usar prioridade abaixo do normal', 'Compartilhar o limite de CPU entre processos',
                'Se desativado, cada processo terá seu próprio limite.', 'Não foi possível salvar esta configuração.', 'Fila de compilação compartilhada', 'Compilações simultâneas', 'Mostrar uso de recursos no chat', 'Compartilhar o limite de testes entre soluções', 'Se desativado, cada solução tem seu próprio limite e as chamadas diretas ao VSTest são independentes.']
        };
        return translations[lang] || translations.en;
    }

    function mountResources(section) {
        const [title, master, note, cpu, build, tests, low, share, help] = resourceStrings();
        const heading = document.createElement('div');
        heading.className = 'codex-vs-diagnostics-heading';
        heading.textContent = title;
        heading.style.marginTop = '16px';
        const group = document.createElement('div');
        group.className = 'codex-vs-diagnostics-group';
        const save = (key, value) => post({ type: 'resource-settings-set', key, value });
        function toggle(key, label, description) {
            const row = createSwitch('workbench-resource-' + key, label, description, true, () =>
                save(key, row.getAttribute('aria-checked') === 'true' ? 0 : 1));
            row.disabled = true;
            group.appendChild(row);
        }
        toggle('enabled', master, note);
        const labels = resourceStrings();
        toggle('queue', labels[10], 'Codex + Claude');
        toggle('sharedTests', labels[13], labels[14]);
        for (const [key, label, max] of [['cpu', cpu, 100], ['jobs', labels[11], 16], ['build', build, 64], ['tests', tests, 16]]) {
            const row = document.createElement('label');
            row.className = 'codex-vs-diagnostics-row';
            const name = document.createElement('span');
            name.className = 'codex-vs-diagnostics-label';
            name.textContent = label;
            const input = document.createElement('input');
            input.id = 'workbench-resource-' + key;
            input.type = 'number';
            input.min = '1';
            input.max = String(max);
            input.disabled = true;
            input.required = true;
            input.style.cssText = 'width:5em;padding:4px 6px;border-radius:5px;color:inherit;background:var(--vscode-input-background,transparent);border:1px solid var(--vscode-input-border,GrayText)';
            input.addEventListener('keydown', event => {
                if (event.key === 'Enter') { event.preventDefault(); input.blur(); }
            });
            input.addEventListener('change', () => {
                if (input.checkValidity()) save(key, input.valueAsNumber);
                else { input.reportValidity(); input.value = input.defaultValue; }
            });
            row.append(name, input);
            group.appendChild(row);
        }
        toggle('lowPriority', low, '');
        toggle('shared', share, help);
        toggle('monitor', labels[12], '.NET · CPU · RAM');
        const error = document.createElement('div');
        error.id = 'workbench-resource-error';
        error.setAttribute('role', 'alert');
        section.append(heading, group, error);
    }

    function updateResources(state) {
        for (const key of ['enabled', 'monitor', 'cpu', 'queue', 'jobs', 'build', 'tests', 'sharedTests', 'lowPriority', 'shared']) {
            const control = document.getElementById('workbench-resource-' + key);
            if (!control) continue;
            control.disabled = (key !== 'enabled' && key !== 'monitor' && !state.enabled) || (key === 'jobs' && !state.queue);
            if (control.type === 'number') {
                control.defaultValue = String(state[key]);
                if (document.activeElement !== control) control.value = control.defaultValue;
            } else control.setAttribute('aria-checked', String(state[key]));
        }
        const error = document.getElementById('workbench-resource-error');
        if (error) error.textContent = state.saved ? '' : resourceStrings()[9];
    }

    window.addEventListener('focus', () => {
        if (isGeneralSettingsRoute()) post({ type: 'resource-settings-request' });
    });

    function mountSetting() {
        mountScheduled = false;
        if (!isGeneralSettingsRoute()) {
            removeSetting();
            return;
        }

        const existing = document.getElementById(settingId);
        if (existing) {
            updateSwitch();
            return;
        }

        const localized = strings();
        const anchor = findComposerSection(localized.composerHeadings);
        if (!anchor || !anchor.parentElement) return;

        installStyles();
        const section = document.createElement('section');
        section.id = settingId;

        const heading = document.createElement('div');
        heading.className = 'codex-vs-diagnostics-heading';
        heading.textContent = localized.group;

        const group = document.createElement('div');
        group.className = 'codex-vs-diagnostics-group';
        group.appendChild(createSwitch(
            'codex-vs-tooltips-toggle', localized.tooltipLabel, localized.tooltipDescription, tooltipsEnabled,
            function () {
                tooltipsEnabled = !tooltipsEnabled;
                updateSwitch();
                post({ type: 'tooltip-settings-set', enabled: tooltipsEnabled });
            }
        ));
        group.appendChild(createSwitch(
            'codex-vs-follow-up-suggestions-toggle', localized.suggestionsLabel, localized.suggestionsDescription, suggestionsEnabled,
            function () {
                suggestionsEnabled = !suggestionsEnabled;
                updateSwitch();
                post({ type: 'follow-up-suggestions-settings-set', enabled: suggestionsEnabled });
            }
        ));
        group.appendChild(createSwitch(
            'codex-vs-ai-follow-up-suggestions-toggle', localized.aiSuggestionsLabel, localized.aiSuggestionsDescription, aiSuggestionsEnabled,
            function () {
                aiSuggestionsEnabled = !aiSuggestionsEnabled;
                updateSwitch();
                post({ type: 'ai-follow-up-suggestions-settings-set', enabled: aiSuggestionsEnabled });
            }
        ));
        group.appendChild(createSwitch(
            'codex-vs-shared-worker-toggle', localized.sharedWorkerLabel, localized.sharedWorkerDescription, sharedWorkerEnabled,
            function () {
                sharedWorkerEnabled = !sharedWorkerEnabled;
                updateSwitch();
                post({ type: 'shared-worker-settings-set', enabled: sharedWorkerEnabled });
            }
        ));
        group.appendChild(createSwitch(
            'codex-vs-diagnostics-toggle', localized.label, localized.description, enabled,
            function () {
                enabled = !enabled;
                updateSwitch();
                post({ type: 'diagnostic-settings-set', enabled: enabled });
            }
        ));
        section.append(heading, group);
        mountResources(section);
        post({ type: 'resource-settings-request' });
        anchor.insertAdjacentElement('afterend', section);
        post({ type: 'shared-worker-settings-request' });
        post({ type: 'diagnostic-settings-request' });
        post({ type: 'tooltip-settings-request' });
        post({ type: 'follow-up-suggestions-settings-request' });
        post({ type: 'ai-follow-up-suggestions-settings-request' });
    }

    function scheduleMount() {
        if (mountScheduled) return;
        mountScheduled = true;
        window.requestAnimationFrame(mountSetting);
    }

    function updateObserverForRoute() {
        if (!isGeneralSettingsRoute()) {
            if (observer) observer.disconnect();
            observer = null;
            mountScheduled = false;
            removeSetting();
            return;
        }

        if (!observer) {
            observer = new MutationObserver(scheduleMount);
            observer.observe(document.documentElement, { childList: true, subtree: true });
        }
        scheduleMount();
    }

    window.addEventListener('codex-host-message', function (event) {
        const message = event.detail;
        if (!message || typeof message !== 'object') return;
        if (message.type === 'navigate-to-route' && typeof message.path === 'string') {
            currentRoute = message.path;
            updateObserverForRoute();
        } else if (message.type === 'tooltip-settings-state') {
            tooltipsEnabled = message.enabled !== false;
            updateSwitch();
        } else if (message.type === 'follow-up-suggestions-settings-state') {
            suggestionsEnabled = message.enabled !== false;
            updateSwitch();
        } else if (message.type === 'resource-settings-state') {
            updateResources(message);
        } else if (message.type === 'shared-worker-settings-state') {
            sharedWorkerEnabled = message.enabled !== false;
            updateSwitch();
        } else if (message.type === 'ai-follow-up-suggestions-settings-state') {
            aiSuggestionsEnabled = message.enabled !== false;
            updateSwitch();
        } else if (message.type === 'diagnostic-settings-state' || message.type === 'diagnostic-logging-changed') {
            enabled = message.enabled === true;
            updateSwitch();
        }
    });

    installStyles();
    updateSwitch();
    updateObserverForRoute();
    post({ type: 'shared-worker-settings-request' });
    post({ type: 'diagnostic-settings-request' });
    post({ type: 'tooltip-settings-request' });
    post({ type: 'follow-up-suggestions-settings-request' });
    post({ type: 'ai-follow-up-suggestions-settings-request' });
})();
