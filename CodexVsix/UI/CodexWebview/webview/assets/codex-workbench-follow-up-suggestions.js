// Contextual follow-up drafts derived from the completed local conversation.
const languages = {
    en: {
        next: text => `Please carry out the next step you described. ${text}`,
        review: file => `Continue with the next open item in ${file}, verify the result, and check it off when complete.`,
        verify: file => `Review the changes in ${file} and run the relevant checks.`,
        fallback: 'Review the result and list any remaining actionable steps.',
        accept: 'Use suggestion'
    },
    de: {
        next: text => `Bitte setze den vorgeschlagenen nächsten Schritt um. ${text}`,
        review: file => `Arbeite den nächsten offenen Punkt in ${file} ab, prüfe das Ergebnis und hake ihn bei Erfolg ab.`,
        verify: file => `Prüfe die Änderungen in ${file} und führe die passenden Tests aus.`,
        fallback: 'Prüfe das Ergebnis und nenne die noch offenen konkreten Schritte.',
        accept: 'Vorschlag übernehmen'
    },
    fr: {
        next: text => `Effectue la prochaine étape proposée. ${text}`,
        review: file => `Traite le prochain point ouvert dans ${file}, vérifie le résultat et coche-le une fois terminé.`,
        verify: file => `Vérifie les modifications dans ${file} et exécute les tests pertinents.`,
        fallback: 'Vérifie le résultat et indique les actions concrètes restantes.',
        accept: 'Utiliser la suggestion'
    },
    es: {
        next: text => `Realiza el siguiente paso propuesto. ${text}`,
        review: file => `Continúa con el siguiente punto pendiente en ${file}, verifica el resultado y márcalo como completado.`,
        verify: file => `Revisa los cambios en ${file} y ejecuta las pruebas pertinentes.`,
        fallback: 'Verifica el resultado e indica los pasos concretos pendientes.',
        accept: 'Usar sugerencia'
    },
    pt: {
        next: text => `Execute a próxima etapa proposta. ${text}`,
        review: file => `Trabalhe no próximo item aberto em ${file}, verifique o resultado e marque-o como concluído.`,
        verify: file => `Revise as alterações em ${file} e execute os testes pertinentes.`,
        fallback: 'Verifique o resultado e indique as próximas ações pendentes.',
        accept: 'Usar sugestão'
    }
};

const languagePatterns = {
    de: /^(?:und|die|der|das|den|dem|ein|eine|ich|du|wir|ist|sind|war|wurde|wurden|werden|noch|offen|jetzt|bitte|danke|kannst|kann|soll|mach|mache|machen|ausser|außer|prüfe|prüfen|fertig|weiter|weiterarbeiten|abgeschlossen|änderungen|mit|ohne|für|nach|vor|auf|umsetzen|aufnehmen|implementieren|implementiert|bestanden|abgehakt|nächsten|schritt|aktualisiere|ja|nein)$/iu,
    fr: /^(?:les|des|une|avec|pour|dans|étape|vérifie|modifications|terminé|est|sont|encore|merci|fais|suivant|résultat|oui|non)$/iu,
    es: /^(?:los|las|una|para|con|siguiente|cambios|prueba|verifica|completado|está|están|gracias|haz|pendiente|resultado|ahora|sí)$/iu,
    pt: /^(?:uma|com|para|não|próxim[oa]|alterações|verifique|concluído|arquivos|teste|obrigado|obrigada|faça|pendente|agora|sim)$/iu,
    en: /^(?:the|and|please|with|for|check|next|changes|completed|verify|complete|finish|then|perform|update|remaining|without|should|could|would|is|are|was|were|you|your|we|this|that|thanks|yes|no)$/iu
};

function languageFromLocale(locale) {
    const language = String(locale || 'en').split(/[-_]/)[0].toLowerCase();
    return languages[language] ? language : 'en';
}

function detectLanguage(text, minimumMatches = 1) {
    const prose = text.replace(/```[\s\S]*?```|`[^`]*`|https?:\/\/\S+|\b[\w.-]+\.[a-z0-9]{1,8}\b/giu, ' ');
    const words = [...new Set((prose.toLowerCase().match(/\p{L}+/gu) || []))];
    const scores = Object.entries(languagePatterns)
        .map(([language, pattern]) => [language, words.filter(word => pattern.test(word)).length])
        .sort((left, right) => right[1] - left[1]);
    return scores[0][1] >= minimumMatches && scores[0][1] > scores[1][1]
        ? scores[0][0]
        : null;
}

function cleanLine(text) {
    return text.replace(/\[([^\]]+)\]\([^\n)]*\)/g, '$1')
        .replace(/^[\s#>*+\-\d.)]+/, '')
        .replace(/\*\*|__|`/g, '')
        .replace(/\s+/g, ' ')
        .trim();
}

function nextStep(assistantText) {
    const marker = /^(?:next (?:step|action)s?|remaining (?:work|steps)|nächste[rn]? (?:schritt[e]?|aktion)|als nächstes|noch offen|siguiente[s]? paso[s]?|próxim[oa]s? (?:passo|etapa)s?|prochaine[s]? étape[s]?|reste à faire)\s*(?:[:–—-]\s*)?(.*)$/iu;
    const lines = assistantText.replace(/```[\s\S]*?```/g, '').split(/\r?\n/);
    for (let index = lines.length - 1; index >= 0; index--) {
        const match = cleanLine(lines[index]).match(marker);
        if (!match) continue;
        const text = cleanLine(match[1]) || cleanLine(lines.slice(index + 1).find(line => line.trim()) || '');
        if (text.length >= 8 && text.length <= 240) return text;
    }
    return null;
}

function fileName(path) {
    return typeof path === 'string' ? path.replace(/\\/g, '/').split('/').pop() : null;
}

function changedFiles(turn) {
    return turn.items.filter(item => item?.type === 'fileChange')
        .flatMap(item => Array.isArray(item.changes) ? item.changes : [])
        .map(change => fileName(change?.path))
        .filter(Boolean);
}

function getUserText(turn) {
    const message = [...(turn?.items ?? [])].reverse().find(item => item?.type === 'userMessage');
    const content = message?.content ?? turn?.params?.input;
    if (typeof content === 'string') return content;
    return Array.isArray(content)
        ? content.filter(item => item?.type === 'text').map(item => item.text || '').join(' ')
        : '';
}

function extractPromptRequest(text) {
    // The WebView prepends English headings for attached files and other context.
    // Use the same request marker as the app-server conversation store.
    const marker = '## My request for Codex:';
    const index = text.lastIndexOf(marker);
    return (index < 0 ? text : text.slice(index + marker.length)).trim();
}

export function buildFollowUpSuggestion(turns, locale) {
    if (!Array.isArray(turns)) return null;
    // The conversation store can append an empty completed placeholder during hydration.
    let index = turns.length - 1;
    while (index >= 0 && turns[index]?.status === 'completed' &&
        !turns[index].turnId && turns[index].items?.length === 0) index--;
    const turn = turns[index];
    if (turn?.status !== 'completed' || turn.error || !Array.isArray(turn.items)) return null;

    const messages = turn.items.filter(item => item?.type === 'agentMessage' && typeof item.text === 'string');
    const assistant = [...messages].reverse().find(item => item.phase === 'final_answer') ?? messages[messages.length - 1];
    if (!assistant?.text.trim()) return null;

    const userText = getUserText(turn);
    const userRequest = extractPromptRequest(userText);
    const assistantText = assistant.text.slice(-12000);
    const uiLanguage = languageFromLocale(locale);
    const recentUserText = userRequest.slice(0, 4000);
    const shortUserLanguage = /^\p{L}+[.!?]?$/u.test(recentUserText.trim()) ? detectLanguage(recentUserText) : null;
    const conversationLanguage = detectLanguage(recentUserText, 2) ?? shortUserLanguage ?? detectLanguage(assistantText, 2) ??
        detectLanguage(recentUserText) ?? detectLanguage(assistantText) ??
        turns.slice(0, index).reverse().map(previous => detectLanguage(extractPromptRequest(getUserText(previous)).slice(0, 4000), 2)).find(Boolean);
    const language = conversationLanguage ?? uiLanguage;
    const words = languages[language];
    const labels = languages[uiLanguage];
    const files = changedFiles(turn);
    const reviewPattern = /\bcode[-_ ]?review(?:[-_][\w.-]+)?\.md\b/iu;
    const reviewFile = files.find(file => reviewPattern.test(file)) ??
        (assistantText.match(reviewPattern)?.[0] || userText.match(reviewPattern)?.[0]);

    const step = nextStep(assistantText);
    const stepLanguage = step ? detectLanguage(step, 2) ?? detectLanguage(assistantText, 2) : null;
    let text;
    if (step && (!stepLanguage || stepLanguage === language)) text = words.next(step);
    else if (reviewFile) text = words.review(reviewFile);
    else if (files.length > 0) text = words.verify(files[0]);
    else text = words.fallback;

    return {
        text,
        ariaLabel: `${labels.accept} (Tab). ${text}`,
        acceptLabel: labels.accept,
        request: {
            turnId: turn.turnId ?? assistant.id ?? null,
            language,
            languageFromConversation: Boolean(conversationLanguage),
            userText: userRequest.slice(0, 2400),
            assistantText: assistantText.slice(-6400),
            files: files.slice(0, 8)
        }
    };
}

export function canAcceptFollowUpSuggestion(event, composer) {
    if (event.key !== 'Tab' || event.shiftKey || event.ctrlKey || event.altKey || event.metaKey ||
        event.isComposing || event.defaultPrevented || !composer.view.hasFocus()) return false;
    const { doc } = composer.view.state;
    return doc.childCount === 1 && doc.firstChild?.content.size === 0;
}

export function getFollowUpSuggestionsEnabled() {
    return document.querySelector('meta[name="codex-follow-up-suggestions-enabled"]')?.getAttribute('content') !== 'false';
}

export function subscribeFollowUpSuggestions(onChange) {
    window.addEventListener('codex-follow-up-suggestions-changed', onChange);
    return () => window.removeEventListener('codex-follow-up-suggestions-changed', onChange);
}

export function getAiFollowUpSuggestionsEnabled() {
    return document.querySelector('meta[name="codex-ai-follow-up-suggestions-enabled"]')?.getAttribute('content') !== 'false';
}

const generatedSuggestions = new Map();

export function getCachedAiSuggestion(key) {
    return generatedSuggestions.get(key);
}

export function storeAiSuggestion(key, value, request) {
    let text = typeof value === 'string' && value.trim() ? value.trim() : null;
    if (text && request?.languageFromConversation) {
        const detected = detectLanguage(text, 2);
        if (detected && detected !== request.language) text = null;
    }
    generatedSuggestions.set(key, text);
    if (generatedSuggestions.size > 48) generatedSuggestions.delete(generatedSuggestions.keys().next().value);
    return text;
}
