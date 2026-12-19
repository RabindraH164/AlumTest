import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';

const clientSource = await readFile(new URL('../TestProject/wwwroot/dotnet-web-worker-client.js', import.meta.url));
const clientModule = await import(`data:text/javascript;base64,${clientSource.toString('base64')}`);

class MockWorker {
    listeners = new Map();
    requests = [];

    constructor() {
        MockWorker.instance = this;
    }

    addEventListener(type, listener) {
        const listeners = this.listeners.get(type) ?? [];
        listeners.push(listener);
        this.listeners.set(type, listeners);
    }

    removeEventListener(type, listener) {
        this.listeners.set(type, (this.listeners.get(type) ?? []).filter(item => item !== listener));
    }

    postMessage(message) {
        if (message.type === 'init') {
            queueMicrotask(() => this.emit('message', { type: 'ready' }));
        } else {
            this.requests.push(message);
        }
    }

    emit(type, data) {
        for (const listener of this.listeners.get(type) ?? []) {
            listener(type === 'message' ? { data } : data);
        }
    }

    terminate() {}
}

test('timed-out concurrent call does not discard another pending request', async () => {
    const originalWorker = globalThis.Worker;
    const originalDocument = globalThis.document;
    const originalSetTimeout = globalThis.setTimeout;
    const originalClearTimeout = globalThis.clearTimeout;
    const timers = new Map();
    let timerId = 0;
    globalThis.Worker = MockWorker;
    globalThis.document = { baseURI: 'https://example.test/' };
    globalThis.setTimeout = callback => {
        const id = ++timerId;
        timers.set(id, callback);
        return id;
    };
    globalThis.clearTimeout = id => timers.delete(id);

    try {
        const client = await clientModule.create(1000);
        assert.equal(timers.size, 0, 'successful initialization clears its timeout');

        const first = client.invoke('first', [], 100);
        const second = client.invoke('second', [], 200);
        const firstRejected = assert.rejects(first, /Worker method 'first' timed out/);
        const firstTimer = timers.keys().next().value;
        timers.get(firstTimer)();
        await firstRejected;

        const secondRequest = MockWorker.instance.requests[1];
        MockWorker.instance.emit('message', { type: 'result', requestId: secondRequest.requestId, result: 'ok' });
        assert.equal(await second, 'ok');
        assert.equal(timers.size, 0, 'settled requests clear both timeouts');
        client.terminate();
    } finally {
        globalThis.Worker = originalWorker;
        globalThis.document = originalDocument;
        globalThis.setTimeout = originalSetTimeout;
        globalThis.clearTimeout = originalClearTimeout;
    }
});
