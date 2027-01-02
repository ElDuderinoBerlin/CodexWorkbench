import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

const shimSource = fs.readFileSync(new URL('../../CodexVsix/UI/CodexWebview/codex-acquire-vscode-api-shim.js', import.meta.url), 'utf8');
const pathAccessor = shimSource.match(/getPathForFile:\s*(function\s*\(file\)\s*\{[\s\S]*?\n\s*\})/);
assert.ok(pathAccessor, 'Locate the shipped clipboard/drop path adapter');
const getPathForFile = vm.runInNewContext('(' + pathAccessor[1] + ')');

const assets = new URL('../../CodexVsix/UI/CodexWebview/webview/assets/', import.meta.url);
const source = name => fs.readFileSync(new URL(name, assets), 'utf8');
const composer = source('composer-B3BCMq_W.js');

test('Only the stop button has a non-interactive pulse that respects reduced motion', () => {
    const shell = fs.readFileSync(new URL('../../CodexVsix/Services/CodexOfficialWebViewShell.cs', import.meta.url), 'utf8');
    const ring = shell.match(/button\[data-workbench-running\]::after\s*\{([^}]+)\}/)[1];
    assert.match(ring, /pointer-events: none/);
    assert.match(ring, /inset: -[\d.]+px/);
    assert.match(shell, /@media \(prefers-reduced-motion: no-preference\)\s*\{\s*#root button\[data-workbench-running\]::after\s*\{\s*animation: workbench-stop-pulse 3s ease-in-out infinite;/);
    assert.match(shell, /@keyframes workbench-stop-pulse\s*\{\s*0%, 100% \{ opacity: 0.08; \}\s*50% \{ opacity: 0.58; \}\s*\}/);
    assert.ok(composer.includes('"data-workbench-running":a===Ho?"true":void 0'));
    const stop = composer.indexOf('if(g===`stop`)');
    assert.match(composer.slice(stop, stop + 700), /Icon:Ho,/);
});

test('Live work folds earlier updates and keeps the current step, tools and user choices visible', () => {
    const view = source('local-conversation-thread-WLjaXjZ7.js');
    assert.ok(view.includes('from "./codex-workbench-progress.js"'));
    const progress = source('codex-workbench-progress.js').replace('export function ', 'function ');
    const groups = view.slice(view.indexOf('function AO('), view.indexOf('function PO('));
    const begin = view.indexOf('liveProgress=W');
    const decision = view.slice(begin, view.indexOf(',Rt=It?', begin));
    const render = vm.runInNewContext(progress + groups + `
        ({entries:Ct, assistant:ve, final:ht=false, saved:_, blocking:Re=false, cancelled:te=false}) => {
            const W=true, H=false, Ot=false, ne=false, VO=[], ${decision};
            return { collapsed:Ft, visible:Ft ? K : Lt, folded:Ft ? Lt : [] };
        }`);
    const step = i => ({ type: 'assistant-message', phase: 'commentary', content: 'Step ' + i });
    const entries = [];
    for (let i = 0; i < 32; i++) {
        const assistant = step(i);
        const streaming = render({ entries, assistant });
        assert.equal(streaming.collapsed, i > 0);
        assert.equal(streaming.folded.length, i * 2);
        entries.push({ kind: 'item', item: assistant }, { kind: 'exploration', items: [{ type: 'exec' }] });
        const working = render({ entries, assistant: null });
        assert.deepEqual([...working.visible], entries.slice(-2));
        assert.equal(working.folded.length, i * 2);
    }

    for (const options of [{ saved: false }, { blocking: true }, { cancelled: true }]) {
        const expanded = render({ entries, ...options });
        assert.equal(expanded.collapsed, false);
        assert.deepEqual([...expanded.visible], entries);
    }
    const final = render({ entries, final: true, assistant: { phase: 'final_answer', content: 'Done' } });
    assert.equal(final.collapsed, true);
    assert.equal(final.folded.length, entries.length);
    assert.equal(final.visible.length, 0);
});

function checkEnterBehavior() {
    const runInNewContext = vm.runInNewContext;
    const settings = source('general-settings-DiLO8WCh.js');
    const overlay = source('anchored-autocomplete-overlay-CI1eFwQP.js');
    const labels = { sendKey: 'Enter', enter: 'Send', ctrlEnter: 'New line', enterHint: 'Shortcuts' };
    const field = 'composerEnterBehavior';
    let selected;
    const row = runInNewContext(settings.slice(settings.indexOf('function Rr('), settings.indexOf('function zr(', settings.indexOf('function Rr('))) + ';Rr', {
        window: { codexEnterText: labels, claudeText: labels },
        S: () => ({}), T: {}, H: key => key === field ? selected : undefined, i: { composerEnterBehavior: field },
        U: (_, key, value) => { assert.equal(key, field); selected = value; },
        $: { jsx: (_, props) => props }, K: {}, Qe: {}
    });
    const from = overlay.indexOf('"Shift-Enter":(e,t)=>Hc(e,t)');
    const to = overlay.indexOf(',"Mod-a":', from);
    assert.ok(from > 0 && to > from);
    const menu = { getState: state => ({ active: state.menu }) };
    const context = { Tt: menu, jt: menu, Lt: menu, Hc: () => 'break', u: { emit: action => calls.push(action) } };
    const calls = [];
    const keys = runInNewContext('({' + overlay.slice(from, to) + '})', context);
    assert.deepEqual(Array.from(row().control.options, item => item.id), ['enter', 'ctrlEnter']);
    assert.equal(row().control.selectedId, 'enter');
    for (const mode of ['enter', 'ctrlEnter', 'enter']) {
        row().control.onSelect(mode);
        context.d = row().control.selectedId;
        assert.equal(context.d, mode);
        for (const childCount of [1, 3]) {
            calls.length = 0;
            const state = { doc: { childCount } };
            assert.equal(keys.Enter({ ...state, menu: true }), true);
            assert.equal(keys['Shift-Enter'](state), 'break');
            assert.deepEqual(calls, []);
            assert.equal(keys.Enter(state), mode === 'enter' ? true : 'break');
            assert.deepEqual(calls, mode === 'enter' ? ['submit'] : []);
            calls.length = 0;
            keys['Mod-Enter'](state);
            assert.deepEqual(calls, ['submit']);
        }
    }
    assert.ok(source('src-DqZHIysr.js').includes('key:`composerEnterBehavior`,schema:G([`enter`,`ctrlEnter`])'));
    assert.ok(composer.includes('Hn===`ctrlEnter`?t&&e.shiftKey'));
    assert.ok(source('service-tier-icons-DkBxdo9w.js').includes('e===`ctrlEnter`?`CmdOrCtrl+Shift+Enter`'));
}

test('Enter sends by default or inserts a new line in both single and multiline drafts', checkEnterBehavior);

function checkLargePaste() {
    const window = {};
    let id = 0;
    const runtime = { window, crypto: { randomUUID: () => String(++id) } };
    vm.runInNewContext(source('../../workbench-paste.js'), runtime);
    const paste = window.workbenchPaste;
    const manager = source('app-server-manager-signals-B8yJv95l.js');
    const app = source('app-main-CV7KqdWX.js');
    const format = manager.slice(manager.indexOf('function qu(e){'), manager.indexOf('function Ju(e)'));
    const queueInput = app.slice(app.indexOf('function bj('), app.indexOf('function xj('));
    const speech = {
        window, Jl: () => null, sd: context => context.fileAttachments.map(file => file.path).join('\n'),
        Au: 'Request', Fd: () => [], Ue: () => [], gt: files => files
    };
    const build = vm.runInNewContext(format + 'const Mt = qu;' + queueInput + ';bj', speech);
    const text = 'Start\r\n' + 'Änderung 🧩 <test>\r\n'.repeat(8000) + 'Ende';
    const items = [];
    const pasteHandler = vm.runInNewContext(composer.slice(composer.indexOf('function Mv('), composer.indexOf('function Nv(')) + ';Mv', {
        window, Bt: () => ({ formatMessage: entry => entry.defaultMessage }), vt: () => ({}), Tt: {},
        Z: { useRef: current => ({ current }), useLayoutEffect() {} }, ba: fn => fn,
        pt: () => 'pending', Ys() {}, r: () => false,
        H: assert.fail, O: assert.fail
    });
    const handler = pasteHandler({
        canceledPendingFileAttachmentIds: new Set(), executionHostId: 'local', getAttachmentGen: () => 1,
        setPendingFileAttachments() {}, setFileAttachments: update => items.push(...update([])),
        setGeneratedPastedTextAttachmentPaths() {}, setPastedTextRestores() {}
    });
    handler.handlePastedText(text);
    const first = items[0];
    assert.equal(first.workbenchPastedText, text);
    const second = paste.create('zweiter Text', 'Pasted text.txt');
    assert.notEqual(first.path, second.path);
    const context = { prompt: '', fileAttachments: [first], addedFiles: [], imageAttachments: [] };
    const plain = build({ context });
    assert.equal(plain.input[0].text, text + '\n');
    assert.equal(plain.attachments.length, 0);
    const queued = JSON.parse(JSON.stringify({ ...context, prompt: 'Bitte prüfen', fileAttachments: [first, second] }));
    const followUp = build({ context: queued });
    assert.equal(followUp.input[0].text, text + '\n\nzweiter Text\n\nBitte prüfen\n');
    assert.equal(followUp.attachments.length, 0);
    const file = { path: 'D:/Fixture/real.txt', label: 'real.txt' };
    queued.fileAttachments = [file, second];
    const mixed = build({ context: queued });
    assert.equal(mixed.attachments[0].path, file.path);
    assert.ok(!mixed.input[0].text.includes('Start'));
    assert.ok(mixed.input[0].text.includes('zweiter Text'));
    assert.ok(!mixed.input[0].text.includes(second.path));
    assert.equal(paste.waiting('file-uploads'), true);
    assert.equal(paste.waiting('loading-local-config'), true);
    assert.equal(paste.waiting('unsupported-image-inputs'), false);
    assert.ok(composer.includes('Qo===oc&&window.workbenchPaste.waiting(oc)'));
    assert.ok(composer.includes('oc!==`empty-message`&&!window.workbenchPaste.waiting(oc)'));
    assert.ok(composer.includes('i.find(t=>t.path===e)?.workbenchPastedText'));
    assert.ok(composer.includes('window.workbenchPaste.files(r.fileAttachments)'));
    assert.ok(composer.includes('window.workbenchPaste.files(d.fileAttachments)'));
}
test('long pastes reach the prompt and survive queue persistence without file references', checkLargePaste);

function checkSpelling() {
    const script = source('../../workbench-spelling.js');
    const editor = { spellcheck: false, lang: '', isConnected: true, contains: node => node === text };
    const text = { nodeType: 3, data: 'unterscheidliche Daten in FinOffice und Class1.cs' };
    const root = { lang: 'de-DE' };
    let menu, update;
    const document = {
        documentElement: root,
        querySelectorAll: () => [editor],
        addEventListener: (type, listener) => { if (type === 'contextmenu') menu = listener; },
        getSelection: () => ({ isCollapsed: true }),
        caretRangeFromPoint: x => ({ startContainer: text, startOffset: x })
    };
    const window = {};
    vm.runInNewContext(script, {
        document, window, Node: { TEXT_NODE: 3 },
        MutationObserver: class { constructor(callback) { update = callback; } observe() {} }
    });
    assert.equal(editor.spellcheck, true);
    assert.equal(editor.lang, 'de-DE');
    root.lang = 'fr-FR';
    update();
    assert.equal(editor.lang, 'fr-FR');
    const click = clientX => menu({ target: { closest: () => editor }, clientX, clientY: 1 });
    click(30);
    assert.equal(window.workbenchSpelling.word(), null);
    click(42);
    assert.equal(window.workbenchSpelling.word(), null);
    click(5);
    assert.equal(window.workbenchSpelling.word(), 'unterscheidliche');
    text.data += '!';
    assert.equal(window.workbenchSpelling.replace('unterscheidliche', 'unterschiedliche'), false);
}
test('composer spelling follows the language and protects identifiers and edited drafts', checkSpelling);

test('account usage control stays accessible before the CLI returns a weekly limit', async () => {
  const { useWorkbenchLimits } = await import(new URL('codex-workbench-limit-hints.js', assets));
  const host = new EventTarget();
  const effects = [];
  let response, anchor;
  const React = {
    Fragment: 'fragment',
    createElement: (type, props, ...children) => ({ type, props, children }),
    useState: initial => {
      if (initial instanceof Set) return [initial, () => {}];
      if (initial === false) return [anchor, value => { anchor = value; }];
      return [response, value => { response = typeof value === 'function' ? value(response) : value; }];
    },
    useReducer: () => [0, () => {}],
    useEffect: effect => effects.push(effect),
    useRef: () => ({ current: null })
  };
  const request = async (method, options) => {
    assert.equal(method, 'send-cli-request-for-host');
    assert.deepEqual(options.params, { hostId: 'local', method: 'account/rateLimits/read', params: {} });
    return { rateLimits: { primary: { windowDurationMins: 10080, usedPercent: 44 } } };
  };
  const render = () => useWorkbenchLimits(React, request, {
    locale: 'en-US', formatNumber: (value, options) => new Intl.NumberFormat('en-US', options).format(value)
  }, null, () => 'Limit');
  const initial = render();
  assert.equal(initial.button.children[0].children[0], 'Usage');
  assert.equal(initial.banner, undefined);
  globalThis.window = host;
  const cleanup = effects[0]();
  try {
    await new Promise(resolve => setImmediate(resolve));
    const updated = render();
    assert.equal(updated.button.children[0].children[0], '44%');
    assert.equal(updated.banner, undefined);
    assert.match(JSON.stringify(updated.button), /Weekly limit/);
    const notification = new Event('codex-host-message');
    notification.detail = {
      type: 'mcp-notification', method: 'account/rateLimits/updated',
      params: {
        rateLimits: { limitId: 'codex', primary: { usedPercent: 23 } },
        rateLimitsByLimitId: { codex: { limitId: 'codex', primary: { usedPercent: 23 } } }
      }
    };
    host.dispatchEvent(notification);
    assert.equal(render().button.children[0].children[0], '23%');
    const reset = Math.floor(Date.now() / 1000) + 3600;
    const limits = notification.detail.params.rateLimitsByLimitId.codex;
    limits.primary.resetsAt = reset;
    limits.secondary = { windowDurationMins: 10080, usedPercent: 12, resetsAt: reset + 86400 };
    host.dispatchEvent(notification);
    const indicator = render().button.children[0];
    indicator.props.onFocus({ currentTarget: {} });
    const tip = render().button.children[1];
    assert.equal(tip.props.role, 'tooltip');
    assert.match(JSON.stringify(tip), /23% used/);
    assert.match(JSON.stringify(tip), /12% used/);
    assert.equal(JSON.stringify(tip).match(/Resets /g).length, 2);
    assert.match(indicator.props['aria-label'], /Resets /);
    indicator.props.onBlur();
    assert.equal(render().button.children[1], null);
  } finally {
    cleanup();
    delete globalThis.window;
  }
});

test('account usage hints use live limit windows and respect dismissal until reset or exhaustion', async () => {
  const { usageWindows, usageWarning } = await import(new URL('codex-workbench-limit-hints.js', assets));
  const now = 1_800_000_000_000;
  const snapshot = {
    limitId: 'codex',
    primary: { windowDurationMins: 300, usedPercent: 92, resetsAt: now / 1000 + 6000 },
    secondary: { windowDurationMins: 10080, usedPercent: 36, resetsAt: now / 1000 + 500000 }
  };
  const response = { rateLimits: snapshot, rateLimitsByLimitId: { codex: snapshot } };
  const windows = usageWindows(response, null, now);
  assert.deepEqual(windows.map(item => item.percent), [92, 36]);
  const warning = usageWarning(windows, new Set());
  assert.equal(warning.minutes, 300);
  const dismissed = new Set([warning.id + ':false']);
  assert.equal(usageWarning(windows, dismissed), undefined);
  snapshot.primary.usedPercent = 100;
  assert.equal(usageWarning(usageWindows(response, null, now), dismissed).percent, 100);
  assert.deepEqual(usageWindows(response, null, now + 6000000).map(item => item.percent), [36]);
  snapshot.primary.resetsAt += 18000;
  snapshot.primary.usedPercent = 90;
  assert.equal(usageWarning(usageWindows(response, null, now), dismissed).percent, 90);
  assert.deepEqual(usageWindows({}, null, now), []);
  assert.deepEqual(usageWindows({ rateLimits: { primary: null, secondary: null } }, null, now), []);
  assert.match(composer, /useWorkbenchLimits\(Z,requestWorkbenchLimits,tn,Se,ug\)/);
  assert.match(composer, /Ap.Body,\{children:\[workbenchLimits.banner/);
  assert.match(composer, /workbenchLimits.button/);
});

test('assistant image paths resolve Windows drives, file URIs and filesystem media URLs to readable local paths', async () => {
  const signals = source('app-server-manager-signals-B8yJv95l.js');
  const pathParser = signals.slice(signals.indexOf('function uT('), signals.indexOf('function dT('));
  const mediaParser = signals.slice(signals.indexOf('function _T('), signals.indexOf('function vT('));
  const imageView = signals.slice(signals.indexOf('function Iw('), signals.indexOf('function Lw('));
  const plugin = source('use-plugins-BPneE92c.js');
  const imageReader = plugin.slice(plugin.indexOf('async function j(e,t,n){let r=M(e)'), plugin.indexOf('var ge=m()'));
  const requests = [];
  const normalize = value => value.replace(/\\/g, '/');
  const absolute = value => /^\/?[A-Za-z]:[\\/]|^\//.test(value);
  const context = vm.createContext({
    URL, A: absolute, T: normalize, O: value => value.replace(/^\/(?=[A-Za-z]:)/, ''),
    Oe: value => /^[A-Za-z]:/.test(value) ? '/' + value : value,
    r: normalize, i: absolute,
    k: { default: { extname: value => value.slice(value.lastIndexOf('.')) } },
    h: async (method, { params }) => { requests.push([method, params.path]); return { contentsBase64: 'AQID' }; },
    re: () => [], ie: { INFINITE: Infinity }, g: { warning() {} },
  });
  vm.runInContext(pathParser + mediaParser + imageView, context);
  context.resolveWorkbenchMediaPath = context._T;
  assert.equal(context.Iw('C:\\Temp\\Bild #1.png'), '/C:/Temp/Bild #1.png');
  assert.equal(context._T('/C:/Temp/Bild%20%231.png'), '/C:/Temp/Bild #1.png');
  assert.equal(context.Iw('file:///C:/Temp/Bild%20%231.png'), '/C:/Temp/Bild #1.png');
  assert.equal(context._T(context.Iw('C:/Temp/100%20.png')), '/C:/Temp/100%20.png');
  assert.equal(context._T('app://fs/@fs/C:/Temp/Bild%20%231.png'), '/C:/Temp/Bild #1.png');
  assert.equal(context._T('https://example.com/image.png'), null);
  // The actual generated-image reader fetches local bytes via the existing host RPC.
  context.A['.png'] = 'image/png';
  vm.runInContext(imageReader, context);
  const cache = { fetchQuery: ({ queryFn }) => queryFn({ signal: undefined }) };
  for (const reference of ['/C:/Temp/Bild #1.png', 'file:///C:/Temp/Bild%20%231.png', 'app://fs/@fs/C:/Temp/Bild%20%231.png']) {
    assert.equal(await context.j(reference, 'local', cache), 'data:image/png;base64,AQID');
  }
  assert.deepEqual(requests, [
    ['read-file-binary', '/C:/Temp/Bild #1.png'],
    ['read-file-binary', 'C:/Temp/Bild #1.png'],
    ['read-file-binary', '/C:/Temp/Bild #1.png'],
  ]);
  assert.equal(context.M('data:image/png;base64,AQID'), null);
  assert.equal(context.M('https://example.com/image.png'), null);
});

test('dropped project and solution names insert plain text without clearing existing draft content', () => {
  const start = composer.indexOf('jt(`add-context-names`');
  const end = composer.indexOf('jt(`add-context-file`', start);
  assert.ok(start >= 0 && end > start);
  let handler, text = 'Review', focused = false;
  const context = vm.createContext({
    jt: (name, callback) => { assert.equal(name, 'add-context-names'); handler = callback; },
    X: { getText: () => text, insertTextAtSelection: value => { text += value; } },
    Do: () => { focused = true; },
  });
  vm.runInContext(composer.slice(start, end), context);
  handler({ names: ['LxCockpit', 'Shared Library', null, ''] });
  assert.equal(text, 'Review LxCockpit, Shared Library ');
  assert.equal(focused, true);
  handler({ names: ['Solution'] });
  assert.equal(text, 'Review LxCockpit, Shared Library Solution ');
});

test('clear draft footer button resets editor text and every attachment using the composer discard path', () => {
  const helperStart = composer.indexOf('function CodexWorkbenchClearDraftButton(');
  const helperEnd = composer.indexOf('function Om(', helperStart);
  const resetStart = composer.indexOf('vc=({discardFileAttachments');
  const resetEnd = composer.indexOf(',yc=', resetStart);
  const footer = composer.match(/addContextButton:\(0,Q\.jsxs\)\(Q\.Fragment,\{children:\[tu,\(0,Q\.jsx\)\(CodexWorkbenchClearDraftButton,\{disabled:vn,onClear:(\(\)=>\{vc\(\{discardFileAttachments:!0\}\),Do\(\)\})/);
  assert.ok(helperStart >= 0 && helperEnd > helperStart && resetStart >= 0 && resetEnd > resetStart && footer);
  const calls = [];
  const state = { text: 'draft', persisted: 'draft', images: ['image'], appshots: ['appshot'],
    files: ['file'], added: ['reference'], pending: ['upload'], captures: ['capture'],
    comments: ['comment'], selected: ['selection'], prior: 'conversation' };
  const set = key => value => { state[key] = typeof value === 'function' ? value(state[key]) : value; };
  const context = vm.createContext({
    Bt: () => ({ formatMessage: entry => entry.defaultMessage }),
    Q: { jsx: (type, props) => ({ type, props }), jsxs: (type, props) => ({ type, props }) },
    Zn: 'Tooltip', Wr: 'Button', ko: 'Trash', Ap: { FooterLabel: 'FooterLabel' },
    X: { setText: set('text') }, H: {}, ur: (_, text) => set('persisted')(text),
    Ra: set('images'), Ba: set('appshots'), Ua: () => set('captures')([]),
    P: (host, files) => calls.push(['discard', host, files]),
    Wi: 'local', wi: state.files, Pa: set('files'), co: set('pending'), Ma: set('added'),
    kc: () => false, ye: null, xe: null, K: null, hi: state.comments, ya: set('comments'),
    xa: set('selected'), _a: (key, value) => { state[key] = value; }, To: set('prior'),
    fo: { current: 4 }, Do: () => calls.push(['focus']),
  });
  vm.runInContext(composer.slice(helperStart, helperEnd), context);
  vm.runInContext('let ' + composer.slice(resetStart, resetEnd) + ';globalThis.clear=' + footer[1], context);
  const button = context.CodexWorkbenchClearDraftButton({ onClear: context.clear, disabled: false }).props.children;
  assert.equal(button.props.type, 'button');
  assert.equal(button.props['aria-label'], 'Clear the draft text and all attachments');
  assert.equal(button.props.children[1].props.children, 'Clear');
  button.props.onClick();
  for (const key of ['images', 'appshots', 'files', 'added', 'pending', 'captures', 'comments', 'selected',
    'mcpAppModelContextAttachments', 'pullRequestChecks']) assert.equal(state[key].length, 0, key);
  for (const key of ['prior', 'pullRequestMergeConflict', 'pendingThreadGoalObjective']) assert.equal(state[key], null, key);
  assert.equal(state.text, '');
  assert.equal(state.persisted, '');
  assert.equal(context.fo.current, 5, 'In-flight attachments from the previous draft are invalidated');
  assert.deepEqual(calls, [['discard', 'local', ['file']], ['focus']]);
  assert.equal(context.CodexWorkbenchClearDraftButton({ onClear: context.clear, disabled: true }).props.children.props.disabled, true);
  for (const name of ['de-DE-C7xCgmxQ.js', 'es-ES-D_6gq5Vt.js', 'es-419-6oeT9nsI.js',
    'fr-FR-CTYhz3Fe.js', 'fr-CA-54lBaEEZ.js', 'pt-PT-DUx_cesk.js', 'pt-BR-D0pO0W-T.js']) {
    const locale = source(name);
    assert.ok(locale.includes('"codexWorkbench.clearDraft.label":`'), name);
    assert.ok(locale.includes('"codexWorkbench.clearDraft.tooltip":`'), name);
  }
});

test('new chat commands discard attached files before sending the host command', () => {
  const script = fs.readFileSync(new URL('../../CodexVsix/UI/CodexWebview/workbench-commands.js', import.meta.url), 'utf8');
  const handlers = {};
  const actions = [];
  const editor = {
    querySelectorAll: () => [], focus() {},
    closest: () => ({ querySelector: selector => selector === '[data-codex-clear-draft]'
      ? { click: () => actions.push('discard') } : null })
  };
  vm.runInNewContext(script, {
    window: {
      addEventListener: (event, handler) => { handlers[event] = handler; },
      acquireVsCodeApi: () => ({ postMessage: message => actions.push(message.command) })
    },
    document: { getSelection: () => ({ selectAllChildren() {} }), execCommand() {} }
  });
  for (const command of ['clear', 'new', 'reset', 'help']) {
    actions.length = 0;
    editor.innerText = '/' + command;
    handlers.keydown({ key: 'Enter', target: { closest: () => editor }, preventDefault() {}, stopImmediatePropagation() {} });
    assert.deepEqual(actions, command === 'help' ? [command] : ['discard', command]);
  }
});

test('editor respects the browser double-click count instead of selecting the entire paragraph', () => {
  const editor = source('anchored-autocomplete-overlay-CI1eFwQP.js');
  const start = editor.indexOf('xo.mousedown=');
  const end = editor.indexOf('var Wo=class', start);
  assert.ok(start >= 0 && end > start);
  const actions = [];
  const context = vm.createContext({
    xo: {}, Ho: () => false, No: () => true, Uo: 'ctrlKey', Mo: event => event,
    Wo: class { constructor() { actions.push('single'); } done() {} },
    zo: () => { actions.push('word'); return false; },
    Bo: () => { actions.push('paragraph'); return true; }, Eo() {},
    Date: { now: () => 100 },
  });
  vm.runInContext(editor.slice(start, end), context);
  const view = { input: { lastClick: { time: 0, type: '', button: 0 } }, posAtCoords: () => ({ pos: 1, inside: 0 }) };
  const prevented = [];
  const click = detail => context.xo.mousedown(view, { detail, button: 0, clientX: 10, clientY: 10, preventDefault() { prevented.push(detail); } });
  // An earlier click near the same word must not turn a new double-click into a triple-click.
  for (const detail of [1, 1, 2, 1, 2, 3]) click(detail);
  assert.deepEqual(actions, ['single', 'single', 'word', 'single', 'word', 'paragraph']);
  assert.deepEqual(prevented, [3], 'Native double-click word selection must remain enabled');
});

test('the router reports the displayed chat after initial navigation and on subsequent switches', () => {
  const app = source('app-main-CV7KqdWX.js');
  const start = app.indexOf('function $j(e)');
  const end = app.indexOf('t[0]!==r', start);
  assert.ok(start >= 0 && end > start);
  const reported = [];
  let pathname = '/';
  let initialized = false;
  const context = vm.createContext({
    Z: { c: () => [] },
    $: { useState: () => [initialized, () => {}], useEffectEvent: f => f, useEffect: f => f() },
    ui: () => ({ pathname }), Rd: () => false, Yu: '/local/older',
    window: { acquireVsCodeApi: () => ({ postMessage: message => reported.push(message.path) }) }
  });
  vm.runInContext(app.slice(start, end) + '}', context);
  context.$j({});
  assert.deepEqual(reported, []);
  pathname = '/local/older';
  context.$j({});
  initialized = true;
  pathname = '/local/newer';
  context.$j({});
  assert.deepEqual(reported, ['/local/older', '/local/newer']);
});

test('queued follow-ups automatically resume after a completed turn, even without an agent message', () => {
  const app = source('app-main-CV7KqdWX.js');
  const start = app.indexOf('function xj({conversationNeedsResume:');
  const end = app.indexOf('function Sj()', start);
  assert.ok(start >= 0 && end > start);
  const queue = vm.createContext({});
  vm.runInContext(app.slice(start, end), queue);
  const state = { hasConversation: true, conversationNeedsResume: false, message: {}, streamRole: { role: 'owner' } };
  assert.equal(queue.xj({ ...state, latestTurn: { status: 'completed', items: [] } }), false);
  assert.equal(queue.xj({ ...state, latestTurn: { status: 'inProgress', items: [] } }), true);
  assert.equal(queue.xj({ ...state, message: { pausedReason: 'Interrupted' }, latestTurn: { status: 'completed' } }), true);
  assert.equal(queue.xj({ ...state, streamRole: { role: 'follower' } }), true);
  assert.match(app, /alreadySent:workbenchAlreadySent/);
  assert.match(app, /if\(workbenchAlreadySent\)\{d\(n,r\.id\);return\}/);
});

test('queued sender rechecks the head after asynchronous acquisition', async () => {
  const app = source('app-main-CV7KqdWX.js');
  const start = app.indexOf('function xj({conversationNeedsResume:');
  const end = app.indexOf('function Cj()', start);
  for (const change of ['none', 'delete', 'reorder', 'pause', 'edit', 'busy']) {
    const effects = [], refs = [], sent = [], releases = [];
    const first = { id: 'a', context: { text: 'a', workspaceRoots: ['D:/Fixture'] } };
    const second = { id: 'b', context: { text: 'b' } };
    const queue = { thread: [first, second] };
    const turn = { status: 'completed', params: {} };
    let grant;
    let acquired = false;
    const state = { get: key => ({ Le: true, gn: false, ht: turn, hn: { role: 'owner' }, Yn: 'local' })[key], watch() {} };
    const context = vm.createContext({
      ...Object.fromEntries(['Le', 'gn', 'ht', 'hn', 'Yn', 'J', 'rt', 'ln'].map(key => [key, key])),
      K: () => state, wa: () => ({ getMaybeForConversationId: () => ({ getHostId: () => 'local' }) }),
      Ta: () => ({ data: queue }), p: { QUEUED_FOLLOW_UPS: 'queue' },
      $: { useEffectEvent: f => f, useRef: current => { const ref = { current }; refs.push(ref); return ref; }, useEffect: f => effects.push(f) },
      on() {}, Pr: { dispatchMessage() {} }, u: x => x, br: () => 'lock', Pd: () => ({ trackMessageEvent() {} }), Xe: {}, St: 'local',
      od: async () => null, Ld: () => true, Bd() {},
      Rr: (method, { params }) => {
        if (method.endsWith('release')) { releases.push(params); return Promise.resolve({ released: true }); }
        if (acquired) return Promise.resolve({ acquired: false });
        acquired = true;
        return new Promise(resolve => { grant = resolve; });
      },
      bj: ({ context }) => ({ input: context.text }), jn: async (_, { params }) => { sent.push(params.input); return { turn: { id: 't' } }; },
      X: { error: assert.fail, warning: assert.fail }, U: String,
    });
    vm.runInContext(app.slice(start, end) + ';Sj()', context);
    effects[0]();
    await new Promise(resolve => setImmediate(resolve));
    if (change === 'delete') refs[0].current = { thread: [second] };
    if (change === 'reorder') refs[0].current = { thread: [second, first] };
    if (change === 'pause') refs[0].current = { thread: [{ ...first, pausedReason: 'paused' }, second] };
    if (change === 'edit') refs[0].current = { thread: [{ ...first, context: { ...first.context, text: 'edited' } }, second] };
    if (change === 'busy') turn.status = 'inProgress';
    grant({ acquired: true });
    await refs[1].current;
    assert.deepEqual(sent, change === 'none' ? ['a'] : [], change);
    assert.equal(releases[0].sent, change === 'none', change);
  }
});

test('native mixed drops use the image composer pipeline and preserve text references', async () => {
  const start = composer.indexOf('jt(`add-context-file`');
  const end = composer.indexOf('let ps=Vc', start);
  const images = [], files = [];
  let handler;
  const context = vm.createContext({
    jt: (_, callback) => { handler = callback; }, Do() {}, Ma() {}, fn: true,
    fo: { current: 1 }, fl: input => files.push(...input),
    nl: image => images.push(image),
    requestWorkbenchImage: async (method, { params }) => {
      assert.equal(method, 'read-dropped-image');
      assert.equal(params.path, 'D:/Fixture/a.png');
      return { url: 'data:image/png;base64,AA==' };
    },
  });
  vm.runInContext(composer.slice(start, end), context);
  handler({ file: { fsPath: 'D:/Fixture/a.png', label: 'a.png' }, image: true });
  handler({ file: { fsPath: 'D:/Fixture/a.cs', label: 'a.cs' }, image: false });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(images.length, 1);
  assert.equal(images[0].localPath, 'D:/Fixture/a.png');
  assert.equal(images[0].src, 'data:image/png;base64,AA==');
  assert.equal(files.length, 1);
  assert.equal(files[0].fsPath, 'D:/Fixture/a.cs');
  handler({ file: { fsPath: 'D:/Fixture/a.png', label: 'a.png' }, image: true });
  context.fo.current++;
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(images.length, 1, 'A stale image read must not attach to the next draft');
});

test('external file drops forward every native File to the WebView2 host without Shift', () => {
  const start = shimSource.indexOf('attachDroppedFiles: function (files) {');
  const end = shimSource.indexOf('getPathForFile:', start);
  assert.ok(start >= 0 && end > start);
  const messages = [];
  const context = vm.createContext({
    CHANNEL: 'codex-webview-ipc', webviewId: 'test',
    window: { chrome: { webview: { postMessageWithAdditionalObjects: (message, objects) => messages.push({ message, objects }) } } },
  });
  const bridge = vm.runInContext('({' + shimSource.slice(start, end) + '})', context);
  const files = [{ name: 'first.cs' }, { name: 'second.log' }];
  assert.equal(bridge.attachDroppedFiles(files), true);
  assert.equal(messages[0].message.message.type, 'attach-dropped-files');
  assert.deepEqual(Array.from(messages[0].objects), files);
  assert.equal(bridge.attachDroppedFiles([]), false);
  context.window.chrome.webview = {};
  assert.equal(bridge.attachDroppedFiles(files), false);
  assert.match(composer, /attachDroppedFiles\?\.\(n\)/);
  assert.doesNotMatch(composer, /Zo\(!e\.shiftKey\)|composer\.dropOverlay\.holdShift/);
  assert.match(composer, /composer\.dropOverlay\.dropToAttach/);
  assert.match(composer, /onRemoveFile:/);
  const dropStart = composer.indexOf('El=e=>{let{imageFiles:t,otherFiles:n}');
  const dropEnd = composer.indexOf(',Ol=(0,Z.useEffectEvent)', dropStart);
  assert.ok(dropStart >= 0 && dropEnd > dropStart);
  const empty = { name: 'empty.cs', size: 0 };
  const text = { name: 'notes.txt', size: 12 };
  const image = { name: 'image.png', size: 24 };
  const attachedFiles = [];
  const attachedImages = [];
  const dropContext = vm.createContext({
    Wi: 'local', _s: () => ({ imageFiles: [image], otherFiles: [text] }),
    window: { electronBridge: { attachDroppedFiles: files => { attachedFiles.push(...files); return true; } } },
    rl: files => attachedImages.push(...files), pl: () => assert.fail('Unexpected path fallback'), Tl: () => {},
  });
  vm.runInContext('let ' + composer.slice(dropStart, dropEnd), dropContext);
  dropContext.event = { dataTransfer: { files: [empty, text, image] }, preventDefault() {} };
  vm.runInContext('El(event)', dropContext);
  assert.deepEqual(attachedFiles, [text, empty]);
  assert.deepEqual(attachedImages, [image]);
});

const managerSource = source('app-server-manager-signals-B8yJv95l.js');
const imageStart = managerSource.indexOf('function fl(');
const imageEnd = managerSource.indexOf('function pl(', imageStart);
assert.ok(imageStart >= 0 && imageEnd > imageStart);
const imageTransport = vm.createContext({});
vm.runInContext(managerSource.slice(imageStart, imageEnd), imageTransport);

test('pasted images use their pixel data, never a filename as a local path', () => {
  const dataUrl = 'data:image/png;base64,AQID';
  const path = getPathForFile({ name: 'image.png', type: 'image/png' });
  assert.equal(path, null);
  const input = imageTransport.fl(dataUrl, { localPath: path });
  assert.equal(input.type, 'image');
  assert.equal(input.url, dataUrl);
  assert.equal(getPathForFile({ fsPath: 'D:\\fotos\\ação.png' }), 'D:\\fotos\\ação.png');
  assert.equal(getPathForFile(null), null);
});

test('the shipped picker classifies and reads images instead of attaching text mentions', async () => {
  const shared = source('src-DqZHIysr.js');
  const start = shared.indexOf('xm=[`png`');
  const end = shared.indexOf('function Em(', start);
  assert.ok(start >= 0 && end > start);
  const classifier = vm.createContext({});
  vm.runInContext('var ' + shared.slice(start, end), classifier);
  const pickerSource = source('thread-side-panel-tabs-Des13tNg.js');
  const pickerStart = pickerSource.indexOf('function cd(e){let t=[],n=[];');
  const pickerEnd = pickerSource.indexOf('var md=', pickerStart);
  assert.ok(pickerStart >= 0 && pickerEnd > pickerStart);
  const png = { label: 'ação 中文.png', path: 'D:/fotos/ação 中文.png', fsPath: 'D:/fotos/ação 中文.png' };
  const text = { label: 'notes.txt', path: 'D:/notes.txt', fsPath: 'D:/notes.txt' };
  const picker = vm.createContext({
    _: classifier.wm, F: 'local', rd: { lookup: () => 'image/png' },
    De: async (method, { params }) => {
      assert.equal(method, 'read-file-binary');
      assert.equal(params.path, png.fsPath);
      return { contentsBase64: 'AQID' };
    },
  });
  vm.runInContext(pickerSource.slice(pickerStart, pickerEnd), picker);
  const classified = picker.cd([png, text]);
  assert.equal(classified.images.length, 1);
  assert.equal(classified.others[0], text);
  const attachment = await picker.fd(classified.images[0]);
  assert.equal(attachment.dataUrl, 'data:image/png;base64,AQID');
  assert.equal(attachment.filename, png.label);
  const input = imageTransport.fl(attachment.dataUrl, { localPath: attachment.localPath });
  assert.equal(input.type, 'localImage');
  assert.equal(input.path, png.fsPath); // The host's tested normalizer supplies the bytes.
});
const labelsStart = composer.indexOf('function tg(');
const labelsEnd = composer.indexOf('var ng=', labelsStart);
assert.ok(labelsStart >= 0 && labelsEnd > labelsStart, 'Locate the shipped reasoning formatter');
const formatter = vm.createContext({});
vm.runInContext(composer.slice(labelsStart, labelsEnd), formatter);

test('the shipped composer labels all runtime efforts without changing existing labels', () => {
  const expected = { none: 'None', minimal: 'Minimal', low: 'Low', medium: 'Medium', high: 'High', xhigh: 'Extra High', max: 'Max', ultra: 'Ultra' };
  for (const [effort, label] of Object.entries(expected)) {
    assert.equal(formatter.tg({ formatMessage: message => message.defaultMessage }, effort), label);
  }
  assert.equal(formatter.tg({ formatMessage: message => message.defaultMessage }, 'future-effort'), 'future-effort');
});

test('Max and Ultra use an existing reasoning icon instead of an undefined component', () => {
  const start = composer.indexOf('var qp=');
  const end = composer.indexOf('function Yp(', start);
  assert.ok(start >= 0 && end > start);
  const icons = vm.createContext(Object.fromEntries(['Aa', 'Oa', 'Ea', 'wa', 'Sa'].map(name => [name, name])));
  vm.runInContext(composer.slice(start, end), icons);
  assert.equal(icons.Jp('max'), icons.Jp('xhigh'));
  assert.equal(icons.Jp('ultra'), icons.Jp('xhigh'));
  assert.equal(icons.Jp('low'), 'Oa');
});

const catalogSource = source('models-and-reasoning-efforts-DZT8Iz86.js');
const catalog = vm.createContext({});
vm.runInContext(catalogSource.slice(0, catalogSource.indexOf('export{')), catalog);
const newModel = {
  model: 'gpt-6.1-sol', displayName: 'GPT-6.1 Sol', isDefault: true, hidden: false,
  defaultReasoningEffort: 'low', supportedReasoningEfforts: [{ reasoningEffort: 'low' }, { reasoningEffort: 'ultra' }],
  availabilityNux: { title: 'A new model is available' }, upgradeInfo: { title: 'Upgrade' },
};

test('dynamic model discovery preserves announcement, upgrade and capability metadata', () => {
  const result = catalog.e({ authMethod: 'chatgpt', availableModels: new Set(), defaultModel: 'gpt-5.5', models: [newModel], useHiddenModels: false });
  assert.equal(result.models[0].availabilityNux, newModel.availabilityNux);
  assert.equal(result.models[0].upgradeInfo, newModel.upgradeInfo);
  assert.equal(result.defaultModel, newModel);
  assert.equal(result.models[0].supportedReasoningEfforts[1].reasoningEffort, 'ultra');
});

const settingsSource = source('use-model-settings-D_RJ6qrG.js');
const settingsStart = settingsSource.indexOf('function z(');
const settingsEnd = settingsSource.indexOf('var V=', settingsStart);
assert.ok(settingsStart >= 0 && settingsEnd > settingsStart);
const settings = vm.createContext({});
vm.runInContext(settingsSource.slice(settingsStart, settingsEnd), settings);

test('saved models are retained and effort validation follows the selected model', () => {
  const oldModel = { ...newModel, model: 'gpt-5.6-sol', isDefault: false };
  const luna = { ...newModel, model: 'gpt-6-luna', defaultReasoningEffort: 'medium', supportedReasoningEfforts: [{ reasoningEffort: 'medium' }, { reasoningEffort: 'max' }] };
  const listModelsData = { models: [newModel, oldModel, luna], defaultModel: newModel };
  const old = settings.B({ userSavedModelString: oldModel.model, userSavedReasoningEffort: 'ultra', listModelsData });
  assert.equal(old.model, oldModel.model);
  assert.equal(old.reasoningEffort, 'ultra');
  const bounded = settings.B({ userSavedModelString: luna.model, userSavedReasoningEffort: 'ultra', listModelsData });
  assert.equal(bounded.model, luna.model);
  assert.equal(bounded.reasoningEffort, 'medium');
  const custom = settings.B({ userSavedModelString: 'company-model', userSavedReasoningEffort: 'high', listModelsData });
  assert.equal(custom.model, 'company-model');
});

const menuLabelsSource = source('reasoning-minimal-BmczWw15.js');
const menuLabelsStart = menuLabelsSource.indexOf('function d(');
const menuLabelsEnd = menuLabelsSource.indexOf('var f=', menuLabelsStart);
assert.ok(menuLabelsStart >= 0 && menuLabelsEnd > menuLabelsStart, 'Locate the label component imported as Da by the chat selector');
const menuLabels = vm.createContext({
  u: { c: size => Array(size).fill(Symbol.for('react.memo_cache_sentinel')) },
  o: { jsx: (type, props) => ({ type, props }) },
  i: 'FormattedMessage',
});
vm.runInContext(menuLabelsSource.slice(menuLabelsStart, menuLabelsEnd), menuLabels);

const normalizationStart = settingsSource.indexOf('function R(');
const normalizationEnd = settingsSource.indexOf('function z(', normalizationStart);
assert.ok(normalizationStart >= 0 && normalizationEnd > normalizationStart);
const chatSelector = vm.createContext({ k: 'medium', Zr: catalog.r });
vm.runInContext(settingsSource.slice(normalizationStart, normalizationEnd), chatSelector);
chatSelector.Hr = chatSelector.R;
const selectorStart = composer.indexOf('function Yp(');
const selectorEnd = composer.indexOf('function Zp(', selectorStart);
assert.ok(selectorStart >= 0 && selectorEnd > selectorStart);
assert.match(composer, /o as Da[^;]+reasoning-minimal-BmczWw15\.js/);
assert.match(composer, /children:A\.map\(e=>\{let\{reasoningEffort:t\}=e;/);
assert.match(composer, /children:\(0,Q\.jsx\)\(Da,\{effort:t\}\)/);
vm.runInContext(composer.slice(selectorStart, selectorEnd), chatSelector);

test('the actual chat menu renders and retains every runtime effort for Sol and Astra', () => {
  for (const model of ['gpt-6.1-sol', 'gpt-6-astra']) {
    const efforts = ['low', 'medium', 'high', 'xhigh', 'max', 'ultra'];
    const models = [{ ...newModel, model, supportedReasoningEfforts: efforts.map(reasoningEffort => ({ reasoningEffort })) }];
    const entries = chatSelector.Yp(models, model);
    assert.deepEqual(Array.from(entries, entry => entry.reasoningEffort), efforts);
    for (const { reasoningEffort } of entries) {
      const rendered = menuLabels.d({ effort: reasoningEffort });
      assert.equal(rendered.type, 'FormattedMessage');
      assert.equal(rendered.props.id, `composer.mode.local.reasoning.${reasoningEffort}.label`);
      assert.equal(chatSelector.Xp(reasoningEffort, entries), reasoningEffort, 'The selected effort survives the actual chat validator');
    }
    assert.equal(menuLabels.d({ effort: 'max' }).props.defaultMessage, 'Max');
    assert.equal(menuLabels.d({ effort: 'ultra' }).props.defaultMessage, 'Ultra');
    assert.equal(menuLabels.d({ effort: 'xhigh' }).props.defaultMessage, 'Extra High');
  }
});

test('chat effort normalization respects each model and future runtime values', () => {
  const luna = [{ ...newModel, model: 'gpt-6-luna', supportedReasoningEfforts: ['medium', 'max'].map(reasoningEffort => ({ reasoningEffort })) }];
  const lunaEntries = chatSelector.Yp(luna, 'gpt-6-luna');
  assert.equal(chatSelector.Xp('max', lunaEntries), 'max');
  assert.equal(chatSelector.Xp('ultra', lunaEntries), 'medium');
  assert.equal(chatSelector.R('future-effort', ['future-effort']), 'future-effort');
  assert.equal(chatSelector.R('future-effort', ['medium']), 'medium');
  assert.equal(menuLabels.d({ effort: 'future-effort' }), 'future-effort');
});


test('composer feature menu passes localized explanations to the native dropdown tooltip', () => {
  const menu = source('thread-side-panel-tabs-Des13tNg.js');
  const locale = source('de-DE-C7xCgmxQ.js');
  for (const [feature, control] of [
    ['attach', 'LeftIcon:re'],
    ['ideContext', 'LeftIcon:Qu'],
    ['plan', 'LeftIcon:as'],
    ['goal', 'LeftIcon:wu'],
    ['plugins', 'alignToParentBottom:p'],
    ['remoteFiles', 'LeftIcon:$u'],
  ]) {
    const id = 'codexWorkbench.tooltip.' + feature;
    assert.ok(menu.includes('tooltipText:(0,$.jsx)(Y,{id:`' + id + '`,defaultMessage:`'));
    const index = menu.indexOf('id:`' + id + '`');
    assert.ok(menu.slice(index, index + 350).includes('}),'+control));
    assert.ok(locale.includes('"' + id + '":`'));
  }
  for (const mode of ['queue', 'steer']) {
    assert.ok(composer.includes('id:`codexWorkbench.tooltip.' + mode + '`,defaultMessage:`'));
    assert.ok(locale.includes('"codexWorkbench.tooltip.' + mode + '":`'));
  }
});

test('each reasoning effort receives an explanation, including future runtime efforts', () => {
  const start = composer.indexOf('function codexWorkbenchReasoningTooltip(');
  const end = composer.indexOf('function tg(', start);
  assert.ok(start >= 0 && end > start);
  const context = vm.createContext({ Q: { jsx: (type, props) => props }, Y: 'FormattedMessage' });
  vm.runInContext(composer.slice(start, end), context);
  const locale = source('de-DE-C7xCgmxQ.js');
  for (const effort of ['none', 'minimal', 'low', 'medium', 'high', 'xhigh', 'max', 'ultra']) {
    const tooltip = context.codexWorkbenchReasoningTooltip({ reasoningEffort: effort });
    assert.equal(tooltip.id, 'codexWorkbench.tooltip.reasoning.' + effort);
    assert.ok(tooltip.defaultMessage.length > 20);
    assert.ok(locale.includes('"' + tooltip.id + '":`'));
  }
  assert.equal(context.codexWorkbenchReasoningTooltip({ reasoningEffort: 'future', description: 'Provider description' }), 'Provider description');
  assert.equal(context.codexWorkbenchReasoningTooltip({ reasoningEffort: 'future' }).id, 'codexWorkbench.tooltip.reasoning.other');
  assert.ok(composer.includes('So.Item,{tooltipText:codexWorkbenchReasoningTooltip(e),"data-reasoning-selected"'));
});


test('tooltip and suggestion settings follow persisted state and localized switches', () => {
  const script = fs.readFileSync(new URL('../../CodexVsix/UI/CodexWebview/codex-visual-studio-diagnostics.js', import.meta.url), 'utf8');
  for (const [language, label, suggestionsLabel, aiLabel] of [
    ['en', 'Show tooltips', 'Show follow-up suggestions', 'Use AI for follow-up suggestions'], ['de', 'Tooltips anzeigen', 'Folgevorschläge anzeigen', 'KI für Folgevorschläge verwenden'],
    ['pt', 'Mostrar dicas', 'Mostrar sugestões de continuidade', 'Usar IA para sugestões de continuidade'], ['es', 'Mostrar información sobre herramientas', 'Mostrar sugerencias de seguimiento', 'Usar IA para sugerencias de seguimiento'],
    ['fr', 'Afficher les infobulles', 'Afficher les suggestions de suivi', 'Utiliser l’IA pour les suggestions de suivi'],
  ]) {
    const elements = new Map(), messages = [], classes = new Set(), listeners = {};
    class Element {
      constructor() { this.attributes = {}; this.children = []; this.style = {}; }
      set id(value) { elements.set(value, this); }
      setAttribute(key, value) { this.attributes[key] = value; }
      getAttribute(key) { return this.attributes[key]; }
      append(...children) { this.children.push(...children); }
      appendChild(child) { this.append(child); }
      addEventListener(type, handler) { this[type] = handler; }
    }
    const root = new Element();
    root.lang = language;
    root.classList = { toggle: (name, state) => state ? classes.add(name) : classes.delete(name) };
    const anchor = { parentElement: root, insertAdjacentElement() {} };
    const suggestionsMeta = new Element();
    suggestionsMeta.setAttribute('content', 'true');
    const aiSuggestionsMeta = new Element();
    aiSuggestionsMeta.setAttribute('content', 'true');
    const document = {
      documentElement: root, head: new Element(),
      querySelector: selector => selector.includes('initial-route') ? { getAttribute: () => '/settings' } :
        selector.includes('codex-tooltips-enabled') ? { getAttribute: () => 'false' } :
        selector.includes('codex-follow-up-suggestions-enabled') ? suggestionsMeta :
        selector.includes('codex-ai-follow-up-suggestions-enabled') ? aiSuggestionsMeta : null,
      getElementById: id => elements.get(id),
      createElement: () => new Element(),
      querySelectorAll: () => [{ textContent: 'Composer', closest: () => anchor }],
    };
    const window = {
      acquireVsCodeApi: () => ({ postMessage: message => messages.push(message) }),
      addEventListener: (type, handler) => { listeners[type] = handler; },
      removeEventListener: (type, handler) => { if (listeners[type] === handler) delete listeners[type]; },
      dispatchEvent: event => listeners[event.type]?.(event),
      requestAnimationFrame: callback => callback(),
    };
    const context = vm.createContext({ document, window, navigator: { language }, MutationObserver: class { observe() {} }, Event: class { constructor(type) { this.type = type; } } });
    vm.runInContext(script, context);
    vm.runInContext(source('codex-workbench-follow-up-suggestions.js').replace(/^export /gm, ''), context);
    const row = elements.get('codex-vs-tooltips-toggle');
    assert.equal(row.attributes['aria-label'], label);
    assert.equal(row.attributes['aria-checked'], 'false');
    assert.ok(classes.has('codex-tooltips-disabled'));
    row.click();
    assert.equal(row.attributes['aria-checked'], 'true');
    assert.ok(!classes.has('codex-tooltips-disabled'));
    assert.ok(messages.some(message => message.type === 'tooltip-settings-set' && message.enabled === true));
    listeners['codex-host-message']({ detail: { type: 'tooltip-settings-state', enabled: false } });
    assert.ok(classes.has('codex-tooltips-disabled'));

    const suggestions = elements.get('codex-vs-follow-up-suggestions-toggle');
    assert.equal(suggestions.attributes['aria-label'], suggestionsLabel);
    assert.equal(suggestions.attributes['aria-checked'], 'true');
    assert.equal(context.getFollowUpSuggestionsEnabled(), true);
    let updates = 0;
    const unsubscribe = context.subscribeFollowUpSuggestions(() => updates++);
    suggestions.click();
    assert.equal(suggestions.attributes['aria-checked'], 'false');
    assert.equal(context.getFollowUpSuggestionsEnabled(), false);
    assert.equal(updates, 1);
    assert.ok(messages.some(message => message.type === 'follow-up-suggestions-settings-set' && message.enabled === false));
    listeners['codex-host-message']({ detail: { type: 'follow-up-suggestions-settings-state', enabled: true } });
    assert.equal(suggestions.attributes['aria-checked'], 'true');
    assert.equal(context.getFollowUpSuggestionsEnabled(), true);
    assert.equal(updates, 2);
    const sharing = elements.get('codex-vs-shared-worker-toggle');
    const cpu = elements.get('workbench-resource-cpu');
    const resourceState = { type: 'resource-settings-state', saved: true, cpu: 30, build: 2, tests: 1, sharedTests: true, queue: true, jobs: 1, enabled: true, shared: true, lowPriority: true };
    assert.ok(messages.some(message => message.type === 'resource-settings-request'));
    listeners['codex-host-message']({ detail: resourceState });
    assert.equal(cpu.value, '30');
    assert.equal(cpu.disabled, false);
    assert.equal(elements.get('workbench-resource-jobs').value, '1');
    assert.equal(elements.get('workbench-resource-build').value, '2');
    listeners['codex-host-message']({ detail: { ...resourceState, queue: false } });
    assert.equal(elements.get('workbench-resource-jobs').disabled, true);
    assert.equal(elements.get('workbench-resource-build').disabled, false);
    cpu.checkValidity = () => true;
    cpu.valueAsNumber = 22;
    cpu.change();
    assert.ok(messages.some(message => message.type === 'resource-settings-set' && message.key === 'cpu' && message.value === 22));
    listeners['codex-host-message']({ detail: { ...resourceState, enabled: false, cpu: 22 } });
    assert.equal(cpu.disabled, true);
    assert.equal(elements.get('workbench-resource-enabled').disabled, false);
    assert.equal(elements.get('workbench-resource-tests').disabled, true);
    assert.equal(elements.get('workbench-resource-sharedTests').disabled, true);
    assert.equal(cpu.value, '22');
    assert.match(sharing.attributes['aria-label'], /Visual Studio|Visual-Studio/);
    assert.equal(sharing.attributes['aria-checked'], 'true');
    sharing.click();
    assert.ok(messages.some(message => message.type === 'shared-worker-settings-set' && message.enabled === false));
    listeners['codex-host-message']({ detail: { type: 'shared-worker-settings-state', enabled: true } });
    assert.equal(sharing.attributes['aria-checked'], 'true');
    const aiRow = elements.get('codex-vs-ai-follow-up-suggestions-toggle');
    assert.equal(aiRow.attributes['aria-label'], aiLabel);
    assert.equal(context.getAiFollowUpSuggestionsEnabled(), true);
    aiRow.click();
    assert.equal(context.getAiFollowUpSuggestionsEnabled(), false);
    assert.equal(context.getFollowUpSuggestionsEnabled(), true);
    assert.equal(updates, 3);
    assert.ok(messages.some(message => message.type === 'ai-follow-up-suggestions-settings-set' && message.enabled === false));
    listeners['codex-host-message']({ detail: { type: 'ai-follow-up-suggestions-settings-state', enabled: true } });
    assert.equal(context.getAiFollowUpSuggestionsEnabled(), true);
    assert.equal(updates, 4);
    unsubscribe();
  }
});

test('all supported translated WebView locales contain every explanatory tooltip', () => {
  const german = source('de-DE-C7xCgmxQ.js');
  const ids = [...german.matchAll(/"(codexWorkbench\.tooltip\.[^"]+)":/g)].map(match => match[1]);
  assert.equal(ids.length, 17);
  for (const name of ['pt-BR-D0pO0W-T.js', 'es-ES-D_6gq5Vt.js', 'fr-FR-CTYhz3Fe.js']) {
    const locale = source(name);
    for (const id of ids) assert.ok(locale.includes('"' + id + '":`'), name + ' ' + id);
  }
});


test('context usage indicator exposes the live token count and an explicit unavailable state', () => {
  const start = composer.indexOf('function Ep(');
  const end = composer.indexOf('function ', start + 12);
  assert.ok(start >= 0 && end > start);
  const cache = Array(31).fill(Symbol.for('react.memo_cache_sentinel'));
  const jsx = (type, props) => ({ type, props });
  const context = vm.createContext({
    $: { c: () => cache }, Q: { jsx, jsxs: jsx }, Y: 'message', Ht: 'number', Tp: 'donut', Zn: 'tooltip', Dp: 'emphasis',
    Bt: () => ({ formatMessage: message => message.id, formatNumber: value => String(value) }),
  });
  vm.runInContext(composer.slice(start, end), context);
  const render = contextUsage => context.Ep({ contextUsage });
  const unknown = render({ percent: null, usedTokens: null, contextWindow: null });
  assert.equal(unknown.props.tooltipContent.props.children[1].props.children.props.id, 'composer.contextUsageIndicator.unavailableAriaLabel');
  const current = render({ percent: 0, usedTokens: 0, contextWindow: 128000 });
  assert.equal(current.props.tooltipContent.props.children[1].props.children.props.id, 'composer.contextWindowUsageStatusLeft');
  const busy = render({ percent: 62.5, usedTokens: 80000, contextWindow: 128000 });
  assert.equal(busy.props.tooltipContent.props.children[2].props.values.usedTokens.props.value, 80);
  assert.equal(busy.props.tooltipContent.props.children[2].props.values.contextWindow.props.value, 128);
  assert.equal(busy.props.children.props.tabIndex, 0);
  assert.equal(busy.props.tooltipClassName, 'codex-context-usage-popover');
  const hostScript = fs.readFileSync(new URL('../../CodexVsix/UI/CodexWebview/codex-visual-studio-diagnostics.js', import.meta.url), 'utf8');
  assert.match(hostScript, /:not\(\.codex-context-usage-popover\)/);
});


test('follow-up suggestions use explicit next steps and review files from the completed turn', async () => {
  const { buildFollowUpSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  const completed = {
    turnId: 'turn-3', status: 'completed', items: [
      { type: 'userMessage', content: [{ type: 'text', text: 'Bitte prüfe die Phase 3 und hake sie ab.' }] },
      { type: 'agentMessage', phase: 'final_answer', text: 'Phase 3 ist abgeschlossen.\n**Nächster Schritt:** Prüfe die Restmenge in Phase 4.' },
      { type: 'fileChange', changes: [{ path: 'D:/Project/Code-Review-Solution.md' }] }
    ]
  };
  const draft = buildFollowUpSuggestion([completed], 'en-US');
  assert.match(draft.text, /Prüfe die Restmenge in Phase 4/);
  assert.equal(draft.request.language, 'de');
  assert.equal(draft.request.turnId, 'turn-3');
  assert.deepEqual(draft.request.files, ['Code-Review-Solution.md']);
  assert.match(draft.ariaLabel, /^Use suggestion \(Tab\)/);
  const review = buildFollowUpSuggestion([{ ...completed, items: completed.items.map(item => item.type === 'agentMessage' ?
    { ...item, text: 'Die Prüfungen wurden im Code-Review-Solution.md dokumentiert.' } : item) }], 'de-DE');
  assert.match(review.text, /nächsten offenen Punkt in Code-Review-Solution.md/);
  assert.match(review.ariaLabel, /^Vorschlag übernehmen \(Tab\)/);
  assert.equal(buildFollowUpSuggestion([{ ...completed, status: 'in_progress' }], 'de-DE'), null);
  assert.equal(buildFollowUpSuggestion([completed, { status: 'interrupted', items: [] }], 'de-DE'), null);
  assert.equal(buildFollowUpSuggestion([], 'de-DE'), null);
  assert.equal(buildFollowUpSuggestion([completed, { turnId: null, status: 'completed', items: [] }], 'en-US').text, draft.text);
  assert.equal(buildFollowUpSuggestion([{ ...completed, error: 'failed' }], 'de-DE'), null);
});

test('follow-up suggestions and acceptance support every extension language without replacing a draft', async () => {
  const { buildFollowUpSuggestion, canAcceptFollowUpSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  for (const [locale, userText, expected] of [
    ['en-US', 'Please check the changes', 'Review the changes'],
    ['de-DE', 'Bitte prüfe die Änderungen', 'Prüfe die Änderungen'],
    ['fr-FR', 'Vérifie les modifications dans le projet', 'Vérifie les modifications'],
    ['es-ES', 'Verifica los cambios para el proyecto', 'Revisa los cambios'],
    ['pt-BR', 'Verifique as alterações para os arquivos', 'Revise as alterações'],
  ]) {
    const turn = { status: 'completed', items: [
      { type: 'userMessage', content: [{ type: 'text', text: userText }] },
      { type: 'agentMessage', phase: 'final_answer', text: 'All checks are complete.' },
      { type: 'fileChange', changes: [{ path: 'src/Example.cs' }] },
    ] };
    assert.ok(buildFollowUpSuggestion([turn], locale).text.startsWith(expected));
  }
  const doc = { childCount: 1, firstChild: { content: { size: 0 } } };
  const controller = { view: { hasFocus: () => true, state: { doc } } };
  assert.equal(canAcceptFollowUpSuggestion({ key: 'Tab' }, controller), true);
  assert.equal(canAcceptFollowUpSuggestion({ key: 'Tab', shiftKey: true }, controller), false);
  assert.equal(canAcceptFollowUpSuggestion({ key: 'Enter' }, controller), false);
  assert.equal(canAcceptFollowUpSuggestion({ key: 'Tab', isComposing: true }, controller), false);
  doc.firstChild.content.size = 10;
  assert.equal(canAcceptFollowUpSuggestion({ key: 'Tab' }, controller), false);
  assert.match(composer, /workbenchShowSuggestion\?workbenchSuggestion\.text:T\?\?Km/);
  assert.match(composer, /X\.setText\(workbenchSuggestion\.text\),X\.focus\(\)/);
  assert.match(composer, /canAcceptFollowUpSuggestion\(e,X\)/);
  assert.match(composer, /workbenchComposerEmpty&&!na&&!ni&&!Vt/);
  assert.match(composer, /workbenchSuggestionsEnabled=\(0,Z\.useSyncExternalStore\)\(subscribeFollowUpSuggestions,getFollowUpSuggestionsEnabled,getFollowUpSuggestionsEnabled\)/);
  assert.match(composer, /!workbenchSuggestionsEnabled\|\|K==null/);
  assert.match(composer, /Zc=!workbenchShowSuggestion&&M_/);
  assert.doesNotMatch(composer, /workbenchDismissed|workbenchSuggestionKey|workbenchSuggestion\.useLabel|workbenchSuggestion\.dismissLabel/);
  const css = source('anchored-autocomplete-overlay-BuS6Xjko.css');
  assert.match(css, /\.codex-workbench-followup-suggestion \.ProseMirror \.placeholder:after\s*\{[^}]*opacity: \.5/);
});

test('German conversation suggestions stay German with an English interface and technical terms', async () => {
  const { buildFollowUpSuggestion, storeAiSuggestion, getCachedAiSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  const makeTurn = (user, assistant) => ({ status: 'completed', turnId: 'language-fixture', items: [
    { type: 'userMessage', content: [{ type: 'text', text: user }] },
    { type: 'agentMessage', phase: 'final_answer', text: assistant },
    { type: 'fileChange', changes: [{ path: 'Docs/Fensterbeobachtung.md' }] }
  ] });
  const germanAnswer = 'Der Mandantenwechsel zwischen Musterfirma und Musterfirma Klon ist für beide Varianten bestanden und abgehakt. Die Phasen 1 bis 4 sind abgeschlossen.';
  for (const user of ['Phase 5', 'Mail-View fertig implementieren, check next', 'bitte in Phasenplan aufnehmen', 'weiter']) {
    const suggestion = buildFollowUpSuggestion([makeTurn(user, germanAnswer)], 'en-US');
    assert.equal(suggestion.request.language, 'de');
    assert.equal(suggestion.request.languageFromConversation, true);
    assert.match(suggestion.text, /^Prüfe die Änderungen/);
    assert.equal(storeAiSuggestion('language-fixture', 'Complete Phase 5 without prior Explorer activation, then perform Phase 6 acceptance testing.', suggestion.request), null);
    assert.equal(getCachedAiSuggestion('language-fixture'), null);
    assert.equal(storeAiSuggestion('language-fixture', 'Schließe Phase 5 ab und prüfe Phase 6.', suggestion.request), 'Schließe Phase 5 ab und prüfe Phase 6.');
  }
  const mixed = buildFollowUpSuggestion([makeTurn('Bitte weiterarbeiten', 'Next step: Complete Phase 5 and update the documentation.')], 'en-US');
  assert.equal(mixed.request.language, 'de');
  assert.doesNotMatch(mixed.text, /Complete Phase/);
});

test('English attachment headings do not determine the language of a German prompt', async () => {
  const { buildFollowUpSuggestion, storeAiSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  const userText = '\n# Files mentioned by the user:\n\n## Checkliste.md: D:\\Project\\Docs\\Checkliste.md\n\n## My request for Codex:\nfertig machen ausser Zweit-Monitor-Test\n';
  const turn = { status: 'completed', turnId: 'attachment-language', items: [
    { type: 'userMessage', content: [{ type: 'text', text: userText }] },
    { type: 'agentMessage', phase: 'final_answer', text: 'Die Hintergrundprüfungen für beide Varianten sind bestanden. Für den Abschluss fehlen noch die sichtbaren Tests mit der Anwendung. Der Zweit-Monitor-Test bleibt wie gewünscht offen.' },
    { type: 'fileChange', changes: [{ path: 'Docs/Checkliste.md' }] }
  ] };
  const result = buildFollowUpSuggestion([turn], 'en-US');
  assert.equal(result.request.language, 'de');
  assert.equal(result.request.userText, 'fertig machen ausser Zweit-Monitor-Test');
  assert.match(result.text, /^Prüfe die Änderungen/);
  assert.equal(storeAiSuggestion('attachment-language', 'Complete the remaining visible tests for both variants, document the results in Checkliste.md, and skip the second-monitor test.', result.request), null);
  assert.equal(storeAiSuggestion('attachment-language', 'Führe die verbleibenden Tests durch und dokumentiere die Ergebnisse.', result.request), 'Führe die verbleibenden Tests durch und dokumentiere die Ergebnisse.');
  const longContext = '# Files mentioned by the user:\n' + 'the next file and the remaining work\n'.repeat(250) + '\n## My request for Codex:\nBitte prüfe die Änderungen.';
  turn.items[0].content[0].text = longContext;
  const longResult = buildFollowUpSuggestion([turn], 'en-US');
  assert.equal(longResult.request.language, 'de');
  assert.equal(longResult.request.userText, 'Bitte prüfe die Änderungen.');
});


test('generated suggestions are cached per conversation turn and remain optional', async () => {
  const { getCachedAiSuggestion, storeAiSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  assert.equal(getCachedAiSuggestion('thread:test-model:turn1'), undefined);
  storeAiSuggestion('thread:test-model:turn1', 'Continue with the next step.');
  assert.equal(getCachedAiSuggestion('thread:test-model:turn1'), 'Continue with the next step.');
  assert.equal(getCachedAiSuggestion('thread:test-model:turn2'), undefined);
  storeAiSuggestion('thread:test-model:turn2', null);
  assert.equal(getCachedAiSuggestion('thread:test-model:turn2'), null);
  assert.match(composer, /workbenchAiKey=workbenchAiEnabled&&workbenchCanShowSuggestion&&workbenchLocalSuggestion/);
  assert.match(composer, /workbenchAiResult\?\.key===workbenchAiKey/);
  assert.match(composer, /requestWorkbenchSuggestion\("generate-follow-up-suggestion",\{params:/);
  assert.match(composer, /signal:t\.signal/);
  assert.match(composer, /\(\)=>t\.abort\(\)/);
});


test('follow-up drafts use the final action, decision or blocker across languages', async () => {
  const { buildFollowUpSuggestion, storeAiSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  const reply = (answer, user = 'Bitte weiterarbeiten', locale = 'en-US') => buildFollowUpSuggestion([{
      status: 'completed', id: 'completed-id', items: [
          { type: 'userMessage', content: user },
          { type: 'agentMessage', text: 'Nächster Schritt: Teste den alten Vorschlag.' },
          { type: 'agentMessage', phase: 'final_answer', text: answer }
      ]
  }], locale);
  const long = reply('Nur die relevanten Tests ausführen.\n\n' +
      '**Als Nächstes** kommen zwei Werkzeuge: `list_modules` zeigt die Module, `find_symbol` findet Symbole darin. ' +
      'Die Freigabe zur Veröffentlichung kann warten. '.repeat(9) + 'Das hält die nächsten Schritte nicht auf.');
  assert.equal(long.text, 'Mach mit list_modules und find_symbol weiter. Führe nur die dafür relevanten Tests aus.');
  assert.equal(long.request.turnId, 'completed-id');
  assert.match(long.ariaLabel, /list_modules/);
  assert.equal(reply('Nächste Schritte:\n1. Implementiere `IndexReader`.\n2. Aktualisiere das Handbuch.').text, 'Implementiere IndexReader.');
  assert.equal(reply('Der Build ist grün. Als Nächstes werde ich die Suche umstellen.').text, 'Bitte die Suche umstellen.');
  assert.equal(reply('Soll ich `CSV` oder `JSON` verwenden?').text, 'Vergleiche CSV und JSON und empfiehl mir eine Variante.');
  assert.match(reply('Der Test `SaveAsync` schlägt fehl.').text, /Ursache.*SaveAsync/);
  for (const text of [
      'Fertig.', 'Keine Tests fehlgeschlagen.', 'Soll ich eine Freigabe erteilen?', 'Soll ich die Änderung pushen?', 'Nächster Schritt: Lösche die Datenbank.',
      'Die Datei ist fertig.\n```text\nNächster Schritt: Überschreibe die Datei.\n```',
      '> Nächster Schritt: Führe den alten Test aus.\nAbgeschlossen.'
  ]) assert.equal(reply(text).text, '', text);
  for (const [locale, user, answer] of [
      ['en', 'Please check the changes.', 'Next step: Implement `ParseEntry`.'],
      ['fr', 'Vérifie les modifications.', 'Prochaine étape : intégrer `ParseEntry`.'],
      ['es', 'Verifica los cambios.', 'Siguiente paso: integrar `ParseEntry`.'],
      ['pt', 'Verifique as alterações.', 'Próximo passo: integrar `ParseEntry`.']
  ]) {
      const draft = reply(answer, user, locale);
      assert.equal(draft.request.language, locale);
      assert.match(draft.text, /ParseEntry/);
  }
  for (const value of ['NONE', 'Mach weiter.', 'Bitte jetzt pushen.', 'Prüfe das Ergebnis und nenne die noch offenen konkreten Schritte.'])
      assert.equal(storeAiSuggestion('empty', value, long.request), null);
  assert.equal(storeAiSuggestion('specific', 'Implementiere list_modules und find_symbol.', long.request), 'Implementiere list_modules und find_symbol.');
  assert.match(composer, /workbenchShowSuggestion=!!workbenchSuggestion\?\.text&&workbenchCanShowSuggestion/);
});

test('AI suggestions are requested only while the composer can show them', async () => {
  const { buildFollowUpSuggestion } = await import(new URL('codex-workbench-follow-up-suggestions.js', assets));
  const start = composer.indexOf('workbenchLocalSuggestion=(0,Z.useMemo)');
  const end = composer.indexOf(',[workbenchAiKey]);', start) + ',[workbenchAiKey]);'.length;
  for (const hidden of [{ qn: [{}] }, { workbenchComposerEmpty: false }, { Ms: true }]) {
    let requests = 0, cleanup, signal;
    const defaults = {
      qn: [], workbenchComposerEmpty: true, Ms: false,
    };
    const context = vm.createContext({
      Z: { useMemo: fn => fn(), useState: () => [null, () => {}], useEffect: fn => { cleanup = fn(); } },
      K: 'thread', h: false, N: false, vn: false, Se: 'model', J: { cwd: 'D:/Fixture' },
      tn: { locale: 'de-DE' }, xt: [{ status: 'completed', turnId: 'turn', items: [{ type: 'agentMessage', text: 'Tests abgeschlossen.' }] }],
      workbenchModelProvider: 'openai', workbenchSuggestionsEnabled: true, workbenchAiEnabled: true,
      buildFollowUpSuggestion, na: false, ni: false, Vt: false, Gc: {}, M_: () => false, D: null, Ds: false, Ns: 0, Fs: 0,
      getCachedAiSuggestion: () => undefined, storeAiSuggestion() {}, AbortController,
      requestWorkbenchSuggestion: (_, options) => { requests++; signal = options.signal; return new Promise(() => {}); },
      ...defaults, ...hidden,
    });
    const run = () => vm.runInContext('{let ' + composer.slice(start, end) + ';globalThis.show=workbenchShowSuggestion}', context);
    run();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(context.show, false);
    assert.equal(requests, 0);
    Object.assign(context, defaults);
    run();
    await new Promise(resolve => setImmediate(resolve));
    // A completed status alone has no local task. AI generation can still supply one.
    assert.equal(context.show, false);
    assert.equal(requests, 1);
    Object.assign(context, hidden);
    cleanup();
    run();
    assert.equal(signal.aborted, true);
    assert.equal(context.show, false);
    Object.assign(context, defaults, { workbenchAiEnabled: false });
    context.xt[0].items[0].text = 'Nächster Schritt: Teste die Suche.';
    run();
    assert.equal(context.show, true);
    assert.equal(requests, 1);
  }
});

test('the actual AI composer effect uses the uniquely imported RPC and tolerates a synchronous failure', async () => {
  const start = composer.indexOf('(0,Z.useEffect)(()=>{if(workbenchAiKey==null)return;');
  const end = composer.indexOf(',[workbenchAiKey]);', start) + ',[workbenchAiKey]);'.length;
  assert.ok(start >= 0 && end > start);
  assert.match(composer, /import\{n as requestWorkbenchSuggestion,n as requestWorkbenchImage\}from".\/vscode-api-CjIlXYxl\.js"/);
  const responses = [];
  const cached = new Map();
  const context = vm.createContext({
    Z: { useEffect: callback => { context.cleanup = callback(); } },
    // The local variable named Ot holds an approval request, never the API function.
    Ot: null,
    workbenchAiKey: 'conversation:turn:model',
    workbenchLocalSuggestion: { request: { turnId: 'turn', assistantText: 'Phase 2 is next.' } },
    K: 'conversation',
    J: { cwd: 'D:/Fixture' },
    Se: 'gpt-6.2-sol',
    workbenchModelProvider: 'openai',
    AbortController, Promise,
    getCachedAiSuggestion: key => cached.get(key),
    storeAiSuggestion: (key, value) => { cached.set(key, value); return value; },
    setWorkbenchAiResult: result => responses.push(result),
    requestWorkbenchSuggestion: (method, options) => {
      assert.equal(method, 'generate-follow-up-suggestion');
      assert.equal(options.params.turnId, 'turn');
      assert.equal(options.params.model, 'gpt-6.2-sol');
      return Promise.resolve({ suggestion: 'Continue with phase 2.' });
    },
  });
  vm.runInContext(composer.slice(start, end), context);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(responses[0].text, 'Continue with phase 2.');
  assert.equal(cached.get(context.workbenchAiKey), 'Continue with phase 2.');
  context.cleanup();
  context.workbenchAiKey = 'conversation:failed-turn:model';
  context.requestWorkbenchSuggestion = () => { throw new Error('RPC unavailable'); };
  assert.doesNotThrow(() => vm.runInContext(composer.slice(start, end), context));
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(cached.get(context.workbenchAiKey), null);
  assert.equal(responses.length, 1, 'A failed AI call leaves the local suggestion available');
  context.cleanup();
});


test('native drop hints appear above the browser and clear without reaching the chat', () => {
  const shell = fs.readFileSync(new URL('../../CodexVsix/Services/CodexOfficialWebViewShell.cs', import.meta.url), 'utf8');
  const start = shell.indexOf('<script>', shell.indexOf('private const string WebView2TransportAdapter'));
  const adapter = shell.slice(start + '<script>'.length, shell.indexOf('</script>', start));
  const attributes = new Map();
  const body = {
    setAttribute: (key, value) => attributes.set(key, value),
    removeAttribute: key => attributes.delete(key),
  };
  let receive;
  const webview = { addEventListener: (name, handler) => { receive = handler; } };
  vm.runInNewContext(adapter, { document: { body }, window: { chrome: { webview } } });
  receive({ data: { type: 'vs-file-drop-hint', text: 'Dateien hier ablegen' } });
  assert.equal(attributes.get('data-vs-file-drop'), 'Dateien hier ablegen');
  receive({ data: { type: 'vs-file-drop-hint', text: '' } });
  assert.equal(attributes.size, 0);
});

test('the actual theme adapter updates descendant palette rules and initial theme on a live change', () => {
  const shell = fs.readFileSync(new URL('../../CodexVsix/Services/CodexOfficialWebViewShell.cs', import.meta.url), 'utf8');
  const start = shell.indexOf('<script>', shell.indexOf('private const string ThemeAdapter'));
  const end = shell.indexOf('</script>', start);
  assert.ok(start >= 0 && end > start);
  const adapter = shell.slice(start + '<script>'.length, end).replace(/""/g, '"');
  const declarations = {}, rootDeclarations = {}, classes = new Set(), listeners = {};
  const root = {
    style: { setProperty: (name, value, priority) => { rootDeclarations[name] = [value, priority]; } },
    classList: { toggle: (name, enabled) => enabled ? classes.add(name) : classes.delete(name) },
  };
  const palette = { sheet: { cssRules: [{ style: { setProperty: (name, value, priority) => { declarations[name] = [value, priority]; } } }] } };
  const document = {
    documentElement: root,
    getElementById: name => name === 'codex-vs-theme-palette' ? palette : null,
    querySelector: () => ({ getAttribute: () => 'light' }),
  };
  vm.runInNewContext(adapter, { document, window: { addEventListener: (name, callback) => { listeners[name] = callback; } } });
  assert.equal(root.style.colorScheme, 'light');
  assert.ok(classes.has('light'));
  listeners.message({ data: { type: 'theme-updated', theme: { variant: 'dark', colors: {
    '--vscode-sideBar-background': '#211B35', '--color-token-input-background': '#333052',
  } } } });
  assert.deepEqual(declarations['--vscode-sideBar-background'], ['#211B35', 'important']);
  assert.deepEqual(declarations['--color-token-input-background'], ['#333052', 'important']);
  assert.deepEqual(rootDeclarations['--color-token-input-background'], ['#333052', 'important']);
  assert.equal(root.style.colorScheme, 'dark');
  assert.ok(classes.has('dark') && !classes.has('light'));
  assert.ok(shimSource.includes("normalizeThemeVariant(readMeta('codex-theme-variant'))"));
});
