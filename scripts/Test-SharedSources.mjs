// Codex Workbench and Claude Workbench keep copies of these files. This check fails when a
// copy changes on one side only. Run it with --update after changing both projects.
// shared-sources.json and this script are identical in both repositories.
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const files = [
    ['CodexVsix/Services/ResourceSettingsMessage.cs', 'ClaudeVsix/Services/ResourceSettingsMessage.cs'],
    ['CodexVsix/Services/ResourceMonitor.cs', 'ClaudeVsix/Services/ResourceMonitor.cs'],
    ['CodexVsix/Services/ResourceSettings.cs', 'ClaudeVsix/Services/ResourceSettings.cs'],
    ['CodexGitWorker/Workbench.Resources.targets', 'ClaudeWorker/Workbench.Resources.targets'],
    ['CodexGitWorker/Workbench.Tasks.cs', 'ClaudeWorker/Workbench.Tasks.cs'],
    ['CodexGitWorker/Workbench.TestRunner.cs', 'ClaudeWorker/Workbench.TestRunner.cs'],
    ['CodexGitWorker/WorkerJob.cs', 'ClaudeWorker/WorkerJob.cs'],
    ['CodexGitWorker/WorktreeDiff.cs', 'ClaudeWorker/WorktreeDiff.cs'],
    ['CodexVsix/Services/CodexDiffArtifactController.cs', 'ClaudeVsix/Services/ClaudeDiffArtifactController.cs'],
    ['CodexVsix/Services/CodexGitWorkerClient.cs', 'ClaudeVsix/Services/ClaudeGitWorkerClient.cs'],
    ['CodexVsix/Services/CodexQueuedFollowUpSendLocks.cs', 'ClaudeVsix/Services/ClaudeQueuedFollowUpSendLocks.cs'],
    ['CodexVsix/Services/CodexVisualStudioTheme.cs', 'ClaudeVsix/Services/VisualStudioTheme.cs'],
    ['CodexVsix/Services/SharedWorkerConnection.cs', 'ClaudeVsix/Services/SharedWorkerConnection.cs'],
    ['CodexVsix/Services/ShellFiles.cs', 'ClaudeVsix/Services/ShellFiles.cs'],
    ['CodexVsix/UI/ChatSpelling.cs', 'ClaudeVsix/UI/ChatSpelling.cs'],
    ['CodexVsix/UI/ChatWindowRendering.cs', 'ClaudeVsix/UI/ChatWindowRendering.cs'],
    ['CodexVsix/UI/CodexFileDrop.cs', 'ClaudeVsix/UI/ClaudeFileDrop.cs'],
    ['CodexVsix/UI/CodexNativeDropTarget.cs', 'ClaudeVsix/UI/ClaudeNativeDropTarget.cs'],
    ...['codex-acquire-vscode-api-shim.js', 'codex-visual-studio-history-guard.js', 'workbench-paste.js', 'workbench-spelling.js', 'workbench-resources.js']
        .map(name => ['CodexVsix/UI/CodexWebview/' + name, 'ClaudeVsix/UI/Webview/' + name])
];

// Product names, using directives and line endings are the only permitted differences.
function hash(root, file) {
    let text = readFileSync(join(root, file), 'utf8').replace(/^\uFEFF/, '').replaceAll('\r\n', '\n');
    if (file.endsWith('.cs')) text = text.replace(/^using [\w.]+;\n/gm, '');
    text = text.replaceAll('Claude', 'Codex').replace(/CodexGitWorker(?!Client)/g, 'CodexWorker')
        .replaceAll('CodexVisualStudioTheme', 'VisualStudioTheme');
    return createHash('sha256').update(text).digest('hex');
}

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const side = existsSync(join(root, 'CodexVsix')) ? 0 : 1;
const manifest = join(root, 'scripts', 'shared-sources.json');
const sibling = process.env.WORKBENCH_SIBLING ??
    resolve(root, '..', ['claude-visual-studio-extension', 'codex-visual-studio-extension'][side]);
const current = Object.fromEntries(files.map(pair => [pair[0], hash(root, pair[side])]));

if (existsSync(join(sibling, files[0][1 - side]))) {
    const different = files.filter(pair => current[pair[0]] !== hash(sibling, pair[1 - side]));
    if (different.length) {
        console.error('These files differ from the other project:\n' + different.map(pair => pair.join(' <> ')).join('\n'));
        process.exit(1);
    }
    console.log('Both projects match.');
} else if (process.argv.includes('--update')) {
    console.error('Check out both projects side by side, or set WORKBENCH_SIBLING, before updating the manifest.');
    process.exit(1);
}

if (process.argv.includes('--update')) {
    const text = JSON.stringify(current, null, 2) + '\n';
    for (const project of [root, sibling]) writeFileSync(join(project, 'scripts', 'shared-sources.json'), text);
    console.log('Updated the manifest in both projects.');
} else {
    const saved = JSON.parse(readFileSync(manifest, 'utf8'));
    const changed = Object.keys(current).filter(name => current[name] !== saved[name]);
    if (changed.length) {
        console.error('Apply these changes to the other project too, then run this script with --update:\n' + changed.join('\n'));
        process.exit(1);
    }
    console.log(`${files.length} shared files match the manifest.`);
}
