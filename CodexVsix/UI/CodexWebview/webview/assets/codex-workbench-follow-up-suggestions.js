// Contextual follow-up drafts derived from the completed local conversation.
const languages = {
    en: {
        start: (step, push) => `Start with step ${step}${push ? ' and keep the commits local for now' : ''}.`,
        offer: action => `Please ${action}.`,
        join: 'and',
        named: 'Continue with %.',
        detail: 'Please work on “%”.',
        problem: 'Find the cause of “%” and suggest a fix.',
        compare: 'Compare % and recommend one of them.',
        ask: 'What would you recommend for “%”, and why?',
        targeted: 'Run only the tests relevant to those changes.',
        review: file => `Continue with the next open item in ${file}, verify the result, and check it off when complete.`,
        verify: file => `Review the changes in ${file} and run the relevant checks.`,
        accept: 'Use suggestion'
    },
    de: {
        start: (step, push) => `Starte mit Schritt ${step}${push ? ' und lass die Commits vorerst lokal' : ''}.`,
        offer: action => `Bitte ${action}.`,
        join: 'und',
        named: 'Mach mit % weiter.',
        detail: 'Nimm dir als Nächstes den Punkt „%“ vor.',
        problem: 'Finde die Ursache für „%“ und schlage eine Lösung vor.',
        compare: 'Vergleiche % und empfiehl mir eine Variante.',
        ask: 'Was empfiehlst du zur Frage „%“ und warum?',
        targeted: 'Führe nur die dafür relevanten Tests aus.',
        review: file => `Arbeite den nächsten offenen Punkt in ${file} ab, prüfe das Ergebnis und hake ihn bei Erfolg ab.`,
        verify: file => `Prüfe die Änderungen in ${file} und führe die passenden Tests aus.`,
        accept: 'Vorschlag übernehmen'
    },
    fr: {
        start: (step, push) => `Commence par l’étape ${step}${push ? ' et garde les commits en local pour le moment' : ''}.`,
        offer: action => `Oui, merci de ${action}.`,
        join: 'et',
        named: 'Continue avec %.',
        detail: 'Occupe-toi maintenant de « % ».',
        problem: 'Trouve la cause de « % » et propose une solution.',
        compare: 'Compare % et recommande une des options.',
        ask: 'Que recommandes-tu pour « % » et pourquoi ?',
        targeted: 'Exécute uniquement les tests liés à ces changements.',
        review: file => `Traite le prochain point ouvert dans ${file}, vérifie le résultat et coche-le une fois terminé.`,
        verify: file => `Vérifie les modifications dans ${file} et exécute les tests pertinents.`,
        accept: 'Utiliser la suggestion'
    },
    es: {
        start: (step, push) => `Empieza por el paso ${step}${push ? ' y deja los commits en local por ahora' : ''}.`,
        offer: action => `Sí, por favor, ${action}.`,
        join: 'y',
        named: 'Continúa con %.',
        detail: 'Ocúpate ahora de «%».',
        problem: 'Busca la causa de «%» y propón una solución.',
        compare: 'Compara % y recomiéndame una opción.',
        ask: '¿Qué recomiendas para «%» y por qué?',
        targeted: 'Ejecuta solo las pruebas pertinentes para esos cambios.',
        review: file => `Continúa con el siguiente punto pendiente en ${file}, verifica el resultado y márcalo como completado.`,
        verify: file => `Revisa los cambios en ${file} y ejecuta las pruebas pertinentes.`,
        accept: 'Usar sugerencia'
    },
    pt: {
        start: (step, push) => `Comece pela etapa ${step}${push ? ' e mantenha os commits locais por enquanto' : ''}.`,
        offer: action => `Sim, por favor, ${action}.`,
        join: 'e',
        named: 'Continue com %.',
        detail: 'Cuide agora de “%”.',
        problem: 'Investigue a causa de “%” e proponha uma solução.',
        compare: 'Compare % e recomende uma opção.',
        ask: 'O que você recomenda para “%” e por quê?',
        targeted: 'Execute apenas os testes relevantes para essas alterações.',
        review: file => `Trabalhe no próximo item aberto em ${file}, verifique o resultado e marque-o como concluído.`,
        verify: file => `Revise as alterações em ${file} e execute os testes pertinentes.`,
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
        .replace(/^\s*(?:#{1,6}\s+|[-*+]\s+(?:\[ \]\s+)?|\d+[.)]\s+)?/, '')
        .replace(/\*\*|__|`/g, '')
        .replace(/\s+/g, ' ')
        .trim();
}

// Read prose one sentence at a time. A long paragraph can contain both an
// immediate task and a decision that the user can safely leave for later.
function sentences(text) {
    return text.replace(/^[ \t]*(`{3,}|~{3,})[^\n]*\n[\s\S]*?(?:^[ \t]*\1[ \t]*$|(?![\s\S]))/gm, '\n')
        .split(/\r?\n/).filter(line => !/^\s*[>|]/.test(line))
        .map(line => line.replace(/^\s*\d+[.)]\s+/, ''))
        .flatMap(line => line.split(/(?<=[.!?])\s+(?=[\p{Lu}*#¿])/u))
        .map(line => line.trim()).filter(Boolean);
}

const nextMarker = /^(?:(?:der|die|the|ich kann|ich würde|wir können|i can|we can|la|les|el|los|o|os)\s+)?(?:next (?:step|action)s?|next up|up next|remaining (?:work|steps)|nächste[rn]? (?:schritt[e]?|aktion)|als nächstes|noch offen|siguiente[s]? paso[s]?|próxim[oa]s? (?:passo|etapa)s?|prochaine[s]? étape[s]?|reste à faire|a continuación|em seguida|ensuite)(?=[\s:,.–—-]|$)[\s:,.–—-]*(.*)$/iu;
const sensitive = /\b(?:push\w*|commit(?:ten|ting|ted)?|publish\w*|deploy\w*|delet\w*|drop|erase|destructive|lösch\w*|veröffent\w*|freig(?:eb|ab)\w*|genehmig\w*|approv\w*|autoris\w*|autoriz\w*|versend\w*|send\w*|transfer\w*|pousser|publier|déployer|envoyer|enviar|publicar|desplegar|implantar|supprimer|eliminar|apagar)\b/iu;
const problem = /(?<!\p{L})(?:failed|failing|fails|blocked|missing|fehlgeschlagen|schlägt fehl|scheitert|blockiert|fehlt|abgebrochen|échoué|échoue|bloqué|manque|falló|falla|bloqueado|falta|falhou|falha)(?!\p{L})/iu;
const offer = /^(?:soll ich|möchtest du,? dass ich|should i|would you like me to|do you want me to|veux-tu que je|¿quieres que|quer que eu)\s+(.+)\?$/iu;
const negated = /\b(?:nicht|kein(?:e|en)?|cannot|not|never|no longer|previously|zuvor|behoben|fixed|resolved|aucun|aucune|ningún|nenhum|sem)\b/iu;
const alternative = /\s(?:oder|or|ou|o)\s/iu;

function codeNames(line) {
    const names = [...line.matchAll(/`([\p{L}_][\p{L}\d_./-]{0,62}(?:\(\))?)`/gu)].map(match => match[1]);
    return [...new Set(names)];
}

function nextDraftFromTask(task, raw, language) {
    const words = languages[language];
    task = task.replace(/^(?:is to |would be to |ist(?: es)?,? |wäre(?: es)?,? |wären |würde ich |kann ich |sollte ich |werde ich |werden wir |können wir |sería |seria )/iu, '');
    if (!task || task.endsWith('?') || alternative.test(task) ||
        /^(?:none|nothing|nichts|nada|ningun[oa])\b/iu.test(task)) return '';
    const names = codeNames(raw);
    // Condense descriptions of named items without copying the entire paragraph.
    if (names.length && (task.length > 170 || /^(?:komm(?:t|en)|folg(?:t|en)|stehen|steht|sind|are|is|vienen|seront|vêm)\b/iu.test(task) ||
        /[:–—]/u.test(task) && names.length > 1)) {
        const list = names.slice(0, 3);
        const joined = list.length === 1 ? list[0] : list.slice(0, -1).join(', ') + ' ' + words.join + ' ' + list.at(-1);
        return words.named.replace('%', joined);
    }
    task = task.replace(/^(?:komm(?:t|en)|folg(?:t|en)|are|is)\s+/iu, '').replace(/[.!]+$/, '').trim();
    if (!task || task.length > 180) return '';
    if (language === 'de') {
        task = task.replace(/^(\p{L}+) ich /iu, '$1 ').replace(/^ich (?:kann|würde) /iu, '')
            .replace(/ zu (\p{Ll}+en)$/u, ' $1').replace(/ dran$/iu, '').replace(/^(?:Der|Die|Das|Den|Eine?) /u, article => article.toLowerCase());
        if (/^(?:bitte|prüfe|teste|erstelle|ergänze|implementiere|aktualisiere|behebe|baue|führe|setze|schreibe|vergleiche|starte|überprüfe|dokumentiere|integriere|entferne)\s/iu.test(task))
            return task[0].toUpperCase() + task.slice(1) + '.';
        if (/\s\p{Ll}+en$/u.test(task)) return words.offer(task);
    }
    if (language === 'en' && /^(?:add|update|check|test|implement|fix|run|review|verify|create|build|refactor|write|compare|finish|complete|integrate)\s/iu.test(task))
        return words.offer(task[0].toLowerCase() + task.slice(1));
    return words.detail.replace('%', () => task);
}

function suggestedAction(assistantText, language, userRequest) {
    const words = languages[language];
    const parts = sentences(assistantText);
    const question = cleanLine(parts.at(-1) || '');
    const choice = question.endsWith('?') && alternative.test(question);
    if (choice && question.length <= 165) {
        const options = codeNames(parts.at(-1));
        if (options.length === 2) return words.compare.replace('%', () => options.join(' ' + words.join + ' '));
        return words.ask.replace('%', () => question);
    }
    const proposed = question.match(offer);
    if (proposed && !choice && question.length <= 200 && !sensitive.test(proposed[1]) && !negated.test(proposed[1])) {
        const action = language === 'de' ? proposed[1].replace(/^dir /iu, 'mir ') : proposed[1];
        return words.offer(action);
    }

    for (let i = parts.length - 1; i >= 0; i--) {
        const line = cleanLine(parts[i]);
        const marker = line.match(nextMarker) ?? line.match(/^(?:ich kann (?:jetzt |noch )?|i can (?:now )?)(.+)$/iu);
        if (!marker || line.endsWith('?')) continue;
        const raw = marker[1] ? parts[i] : parts[i + 1] || '';
        const task = marker[1] || cleanLine(raw);
        if (!task || sensitive.test(task) || negated.test(task)) break;
        // Extract identifiers from the original Markdown before stripping formatting.
        const draft = nextDraftFromTask(task, raw, language);
        if (draft && !/test|prüf|prueba|vérif/iu.test(draft) &&
            /(?:nur (?:noch )?(?:die )?tests?,? die .{0,55}passen|nur (?:die )?(?:passenden|relevanten|betroffenen) tests?|only (?:the )?(?:relevant|targeted) tests?|uniquement les tests pertinents|solo las pruebas pertinentes|apenas os testes relevantes)/iu.test(userRequest + '\n' + assistantText))
            return draft + ' ' + words.targeted;
        if (draft) return draft;
        break;
    }

    const closing = parts.slice(-6).reverse();
    for (const raw of closing) {
        const line = cleanLine(raw);
        const step = line.match(/(?:^|\s)(?:schritt|step|étape|paso|passo|etapa)\s+(\d{1,3})\b/iu);
        if (step && !sensitive.test(line) && !negated.test(line) &&
            /\b(?:beginn(?:en|e)?|anfangen|starte[n]?|start|begin|commencer|empezar|comenzar|começar|iniciar)\b/iu.test(line))
            return words.start(step[1], /\b(?:push\w*|pousser|enviar)\b/iu.test(assistantText));
    }
    for (const raw of closing) {
        const line = cleanLine(raw);
        if (problem.test(line) && !negated.test(line) && !/^no /iu.test(line) && line.length <= 155 &&
            !line.endsWith('?') && !sensitive.test(line))
            return words.problem.replace('%', () => line.replace(/[.!]+$/, ''));
    }
    return '';
}

function finalAnswer(turn) {
    const messages = (turn.items ?? []).filter(item => item?.type === 'agentMessage' && typeof item.text === 'string');
    return [...messages].reverse().find(item => item.phase === 'final_answer') ?? messages.at(-1);
}

function recentContext(turns, index) {
    return turns.slice(0, index).filter(turn => turn?.status === 'completed' && !turn.error)
        .slice(-2).map(turn => {
            const answer = finalAnswer(turn);
            return {
                user: extractPromptRequest(getUserText(turn)).slice(0, 700),
                assistant: (answer?.text ?? '').slice(-900)
            };
        }).filter(turn => turn.user || turn.assistant);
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
    return text.split(/## My request for (?:Codex|Claude):/iu).at(-1).trim();
}

export function buildFollowUpSuggestion(turns, locale) {
    if (!Array.isArray(turns)) return null;
    // The conversation store can append an empty completed placeholder during hydration.
    let index = turns.length - 1;
    while (index >= 0 && turns[index]?.status === 'completed' &&
        !turns[index].turnId && turns[index].items?.length === 0) index--;
    const turn = turns[index];
    if (turn?.status !== 'completed' || turn.error || !Array.isArray(turn.items)) return null;

    const assistant = finalAnswer(turn);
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

    const replyLanguage = detectLanguage(assistantText, 2);
    let text = (!replyLanguage || replyLanguage === language)
        ? suggestedAction(assistantText, language, recentUserText) : '';
    if (!text && reviewFile) text = words.review(reviewFile);
    if (!text && files.length) text = words.verify(files[0]);
    // Keep the request available for optional AI generation even without a local draft.
    if (text.length > 250) text = '';

    return {
        text,
        ariaLabel: `${labels.accept} (Tab). ${text}`,
        acceptLabel: labels.accept,
        request: {
            turnId: turn.turnId ?? turn.id ?? assistant.id ?? null,
            language,
            languageFromConversation: Boolean(conversationLanguage),
            recentTurns: recentContext(turns, index),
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

// An optional generated draft should never replace a concrete local one with boilerplate.
const genericReply = /^(?:prüfe das ergebnis und nenne die noch offenen konkreten schritte|review the result and list any remaining actionable steps|vérifie le résultat et indique les actions concrètes restantes|verifica el resultado e indica los pasos concretos pendientes|verifique o resultado e indique as próximas ações pendentes|mach weiter|weiter|continue(?: with the next step)?|continuez|continúa|prossiga)[.!]?$/iu;

export function storeAiSuggestion(key, value, request) {
    let text = typeof value === 'string' && value.trim() ? value.trim() : null;
    if (text && (text.length > 250 || /^NONE[.!]?$/iu.test(text) || (request && genericReply.test(text)))) text = null;
    if (text && request && sensitive.test(text) && !text.endsWith('?')) text = null;
    if (text && request?.languageFromConversation) {
        const detected = detectLanguage(text, 2);
        if (detected && detected !== request.language) text = null;
    }
    generatedSuggestions.set(key, text);
    if (generatedSuggestions.size > 48) generatedSuggestions.delete(generatedSuggestions.keys().next().value);
    return text;
}
