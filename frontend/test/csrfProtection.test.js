const test = require('node:test');
const assert = require('node:assert/strict');
const { createCsrfProtection } = require('../middleware/csrfProtection');

function invoke(middleware, method, headers = {}) {
    const req = { method, path: headers.path, get: (name) => headers[name.toLowerCase()] };
    const res = {
        statusCode: 200,
        body: null,
        status(code) { this.statusCode = code; return this; },
        json(body) { this.body = body; return this; }
    };
    let nextCalled = false;
    middleware(req, res, () => { nextCalled = true; });
    return { res, nextCalled };
}

test('allows safe methods without Origin', () => {
    const result = invoke(createCsrfProtection(['https://pg.example']), 'GET');
    assert.equal(result.nextCalled, true);
});

test('allows state-changing requests from configured origin', () => {
    const result = invoke(createCsrfProtection(['https://pg.example']), 'POST', { origin: 'https://pg.example' });
    assert.equal(result.nextCalled, true);
});

test('allows configured origin derived from Referer', () => {
    const result = invoke(createCsrfProtection(['https://pg.example']), 'PATCH', { referer: 'https://pg.example/account' });
    assert.equal(result.nextCalled, true);
});

test('rejects missing and untrusted origins on state-changing requests', () => {
    const middleware = createCsrfProtection(['https://pg.example']);
    const missing = invoke(middleware, 'POST');
    const foreign = invoke(middleware, 'DELETE', { origin: 'https://attacker.example' });
    assert.equal(missing.res.statusCode, 403);
    assert.equal(foreign.res.statusCode, 403);
});
