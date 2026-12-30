// Minimal Codex app server for the shared worker tests. It sends no model request.
import { createHash } from 'node:crypto';
import { appendFileSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { createInterface } from 'node:readline';

const log = process.env.FIXTURE_LOG;
const ignoreInterrupt = process.env.FIXTURE_IGNORE_INTERRUPT === '1';
const startDelay = Number(process.env.FIXTURE_START_DELAY ?? 0);
const turns = new Map();
let next = 0;
writeFileSync(log + '.pid', String(process.pid));

function handle(request, send) {
    const { id, method, params } = request;
    if (method === 'turn/start') {
        const turnId = 'turn-' + ++next;
        // The growing file stands for a command that keeps changing the workspace.
        turns.set(turnId, setInterval(() => appendFileSync(log + '.' + params.threadId, 'x'), 20));
        setTimeout(() => {
            send({ id, result: { turn: { id: turnId, status: 'inProgress' } } });
            send({ method: 'turn/started', params: { threadId: params.threadId, turn: { id: turnId } } });
        }, startDelay);
    } else if (method === 'turn/interrupt') {
        appendFileSync(log + '.interrupts', params.turnId + '\n');
        if (ignoreInterrupt) return;
        clearInterval(turns.get(params.turnId));
        send({ id, result: {} });
        send({ method: 'turn/completed', params: { threadId: params.threadId, turn: { id: params.turnId, status: 'interrupted' } } });
    } else if (method === 'thread/start') {
        send({ id, result: { thread: { id: params.name } } });
    } else if (id !== undefined) {
        send({ id, result: {} });
    }
}

if (process.argv.some(value => value.startsWith('ws://'))) {
    const server = createServer();
    server.on('upgrade', (request, socket) => {
        const accept = createHash('sha1').update(request.headers['sec-websocket-key'] + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64');
        socket.write('HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ' + accept + '\r\n\r\n');
        socket.on('error', () => { });
        const send = message => {
            const data = Buffer.from(JSON.stringify(message));
            const header = data.length < 126 ? Buffer.from([0x81, data.length]) : Buffer.from([0x81, 126, data.length >> 8, data.length & 255]);
            if (socket.writable) socket.write(Buffer.concat([header, data]));
        };
        let buffer = Buffer.alloc(0);
        socket.on('data', chunk => {
            buffer = Buffer.concat([buffer, chunk]);
            while (buffer.length >= 6) {
                let length = buffer[1] & 127;
                let start = 2;
                if (length === 126) { length = buffer.readUInt16BE(2); start = 4; }
                if (buffer.length < start + 4 + length) return;
                const mask = buffer.subarray(start, start + 4);
                const data = Buffer.from(buffer.subarray(start + 4, start + 4 + length)).map((byte, i) => byte ^ mask[i & 3]);
                const opcode = buffer[0] & 15;
                buffer = buffer.subarray(start + 4 + length);
                if (opcode === 1) handle(JSON.parse(data), send);
            }
        });
    });
    server.listen(0, '127.0.0.1', () => console.error('  listening on: ws://127.0.0.1:' + server.address().port));
} else {
    createInterface({ input: process.stdin })
        .on('line', line => handle(JSON.parse(line), message => console.log(JSON.stringify(message))))
        .on('close', () => process.exit(0));
}
