// Runs the built worker against a simulated CLI. Set WORKBENCH_WORKER to test another executable.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync } from 'node:fs';
import net from 'node:net';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const worker = process.env.WORKBENCH_WORKER ??
    resolve(here, '../../CodexVsix.Tests/bin/Release/net472/git-worker/CodexGitWorker.exe');
const fixture = join(here, 'fixtures', 'simulated-codex.mjs');
const wait = milliseconds => new Promise(done => setTimeout(done, milliseconds));
const size = file => existsSync(file) ? statSync(file).size : 0;

async function until(condition, message, timeout = 10000) {
    for (const end = Date.now() + timeout; Date.now() < end; await wait(20)) if (await condition()) return;
    assert.fail(message);
}

async function grows(file) {
    const before = size(file);
    await wait(300);
    return size(file) > before;
}

async function start(t, environment = {}) {
    const root = mkdtempSync(join(tmpdir(), 'codex-shared-test-'));
    const log = join(root, 'fixture');
    const name = 'CodexWorkbench-' + randomUUID();
    const child = spawn(worker, ['shared', name], { stdio: 'ignore' });
    const pipe = process.platform === 'win32' ? '\\\\.\\pipe\\' + name : join(tmpdir(), 'CoreFxPipe_' + name);
    const pid = () => Number(readFileSync(log + '.pid', 'utf8'));
    t.after(async () => {
        child.kill();
        try { process.kill(pid()); } catch { }
        await wait(200);
        rmSync(root, { recursive: true, force: true, maxRetries: 5 });
    });

    async function connect() {
        let socket;
        await until(() => new Promise(done => {
            socket = net.connect(pipe);
            socket.once('connect', () => done(true));
            socket.once('error', () => done(false));
        }), 'The worker did not open its pipe');
        socket.on('error', () => { });
        const lines = [];
        createInterface({ input: socket }).on('line', line => lines.push(line.replace(/^\uFEFF/, ''))).on('error', () => { });
        const send = message => socket.write((typeof message === 'string' ? message : JSON.stringify(message)) + '\n');
        send('app-server');
        send({
            fileName: process.execPath, arguments: '"' + fixture + '" app-server --listen stdio://',
            environment: { FIXTURE_LOG: log, ...environment }
        });
        await until(() => lines.includes('ready'), 'The shared server did not become ready');
        let id = 0;
        const request = async (method, params = {}) => {
            const key = ++id;
            send({ id: key, method, params });
            let reply;
            await until(() => reply = lines.map(line => line.startsWith('{') ? JSON.parse(line) : {}).find(line => line.id === key), 'No reply to ' + method);
            return reply;
        };
        await request('initialize');
        send({ method: 'initialized' });
        return { request, send, lines, close: () => socket.destroy() };
    }

    async function open(mode, request) {
        let socket;
        await until(() => new Promise(done => {
            socket = net.connect(pipe);
            socket.once('connect', () => done(true));
            socket.once('error', () => done(false));
        }), 'The worker did not open its pipe');
        socket.on('error', () => { });
        socket.write(mode + '\n' + JSON.stringify(request) + '\n');
        return new Promise(done => { let text = ''; socket.on('data', data => text += data); socket.on('close', () => done(text)); });
    }

    const alive = () => { try { process.kill(pid(), 0); return true; } catch { return false; } };
    return { connect, open, log, alive };
}

test('Closing a client interrupts its turn and leaves other clients running', async t => {
    const host = await start(t);
    const first = await host.connect();
    const second = await host.connect();
    await first.request('turn/start', { threadId: 'a' });
    await second.request('turn/start', { threadId: 'b' });
    first.close();
    await until(async () => !await grows(host.log + '.a'), 'The abandoned turn kept running');
    assert.ok(await grows(host.log + '.b'), 'The turn of another window was interrupted');
    assert.equal(readFileSync(host.log + '.interrupts', 'utf8').trim(), 'turn-1');
    assert.ok((await second.request('config/read')).result);
    assert.ok(!second.lines.some(line => line.includes('workbench-interrupt-')));
});

test('A turn whose id arrives after the client left is interrupted', async t => {
    const host = await start(t, { FIXTURE_START_DELAY: '600' });
    const client = await host.connect();
    client.send({ id: 'early', method: 'turn/start', params: { threadId: 'a' } });
    await wait(200);
    client.close();
    await until(() => existsSync(host.log + '.interrupts'), 'The late turn was not interrupted');
    assert.ok(!await grows(host.log + '.a'));
});

test('A server that ignores the interrupt ends with its last client', async t => {
    const host = await start(t, { FIXTURE_IGNORE_INTERRUPT: '1' });
    const client = await host.connect();
    await client.request('turn/start', { threadId: 'a' });
    client.close();
    await until(() => !host.alive(), 'The unresponsive server kept running');
    assert.ok(!await grows(host.log + '.a'));
    // A new client gets a fresh server from the same worker.
    assert.ok((await (await host.connect()).request('config/read')).result);
});

test('An unresponsive turn never takes down another window', async t => {
    const host = await start(t, { FIXTURE_IGNORE_INTERRUPT: '1' });
    const first = await host.connect();
    const second = await host.connect();
    await first.request('turn/start', { threadId: 'a' });
    first.close();
    await wait(6000);
    assert.ok(host.alive());
    assert.ok((await second.request('config/read')).result);
});

test('An isolated prompt uses the timeout of its request', async t => {
    const host = await start(t);
    const prompt = (script, timeoutSeconds) => host.open('follow-up-suggestion',
        { fileName: process.execPath, arguments: '-e "' + script + '"', prompt: 'x', environment: {}, timeoutSeconds });
    const begin = Date.now();
    assert.equal((await prompt('setTimeout(()=>{},20000)', 1)).trim(), '');
    assert.ok(Date.now() - begin < 8000, 'The short timeout was ignored');
    const answer = "console.log(JSON.stringify({type:'item.completed',item:{type:'agent_message',text:'done'}}))";
    assert.match(await prompt(answer, 30), /"done"/);
});

test('A finished turn is not interrupted', async t => {
    const host = await start(t);
    const client = await host.connect();
    const reply = await client.request('turn/start', { threadId: 'a' });
    await client.request('turn/interrupt', { threadId: 'a', turnId: reply.result.turn.id });
    await until(() => client.lines.some(line => line.includes('turn/completed')), 'The turn did not complete');
    client.close();
    await wait(500);
    assert.equal(readFileSync(host.log + '.interrupts', 'utf8').trim(), 'turn-1');
    assert.ok(host.alive());
});
