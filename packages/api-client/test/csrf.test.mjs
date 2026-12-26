import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import createClient from 'openapi-fetch';
import { csrfFetch, csrfHeader } from '../src/csrf.ts';

const origin = 'https://a.demo.localhost';

/** A browser's cookie jar and the API behind it: the token endpoint sets a new token each call. */
function fakeBrowser({
  refuse = [],
  clearOnRefusal = true,
  tokenPath = '/api/auth/csrf-token',
  tokenProblem,
} = {}) {
  const jar = new Map();
  const sent = [];
  let issued = 0;
  globalThis.document = {
    get cookie() {
      return [...jar].map(([name, value]) => `${name}=${value}`).join('; ');
    },
  };

  // Browsers refuse a fetch called as a method of another object ('Illegal invocation').
  async function fetch(request) {
    if (this !== undefined && this !== globalThis) {
      throw new TypeError('Illegal invocation');
    }

    const path = new URL(request.url).pathname;
    sent.push({
      method: request.method,
      path,
      token: request.headers.get(csrfHeader),
      key: request.headers.get('Idempotency-Key'),
      body: await request.text(),
    });
    if (path === tokenPath && tokenProblem) {
      return Response.json(tokenProblem, {
        status: tokenProblem.status,
        headers: { 'Content-Type': 'application/problem+json' },
      });
    }

    if (path === tokenPath) {
      issued += 1;
      jar.set('__Host-XSRF-TOKEN', `token-${issued}`);
      return new Response(null, { status: 204 });
    }

    const code = refuse.shift();
    if (code !== undefined) {
      if (clearOnRefusal) {
        jar.delete('__Host-XSRF-TOKEN');
      }
      return Response.json(
        { status: 403, code },
        { status: 403, headers: { 'Content-Type': 'application/problem+json' } },
      );
    }

    return new Response(null, { status: 204 });
  }

  const client = createClient({
    baseUrl: origin,
    fetch: tokenPath === '/api/auth/csrf-token' ? csrfFetch(fetch) : csrfFetch(fetch, tokenPath),
  });
  return { client, jar, sent };
}

let savedDocument;
beforeEach(() => {
  savedDocument = globalThis.document;
});
afterEach(() => {
  globalThis.document = savedDocument;
});

test('a write fetches a token when the jar has none, then sends it', async () => {
  const { client, sent } = fakeBrowser();

  const { response } = await client.POST('/api/auth/sign-out');

  assert.equal(response.status, 204);
  assert.deepEqual(
    sent.map(({ method, path, token }) => [method, path, token]),
    [
      ['GET', '/api/auth/csrf-token', null],
      ['POST', '/api/auth/sign-out', 'token-1'],
    ],
  );
});

test('every write method carries the token from the jar; reads carry none', async () => {
  const { client, jar, sent } = fakeBrowser();
  jar.set('__Host-XSRF-TOKEN', 'from-jar');

  for (const method of ['POST', 'PUT', 'PATCH', 'DELETE', 'GET']) {
    await client.request(method.toLowerCase(), '/api/backoffice/probe');
  }

  assert.deepEqual(
    sent.map(({ method, token }) => [method, token]),
    [
      ['POST', 'from-jar'],
      ['PUT', 'from-jar'],
      ['PATCH', 'from-jar'],
      ['DELETE', 'from-jar'],
      ['GET', null],
    ],
  );
});

test('a cookie value is decoded before it is sent', async () => {
  const { client, jar, sent } = fakeBrowser();
  jar.set('__Host-XSRF-TOKEN', 'a%2Bb');

  await client.POST('/api/auth/sign-out');

  assert.equal(sent.at(-1).token, 'a+b');
});

test('a write refused for its token gets a new token and is sent again once, body and all', async () => {
  const { client, jar, sent } = fakeBrowser({ refuse: ['csrf.token_invalid'] });
  jar.set('__Host-XSRF-TOKEN', 'stale');

  const { response } = await client.POST('/api/auth/sign-in', {
    body: { email: 'a@example.test', password: 'p' },
  });

  assert.equal(response.status, 204);
  assert.deepEqual(
    sent.map(({ method, path, token }) => [method, path, token]),
    [
      ['POST', '/api/auth/sign-in', 'stale'],
      ['GET', '/api/auth/csrf-token', null],
      ['POST', '/api/auth/sign-in', 'token-1'],
    ],
  );
  assert.equal(sent[2].body, sent[0].body);
});

test('a token refusal that leaves the stale token in the jar still gets a new one', async () => {
  const { client, jar, sent } = fakeBrowser({
    refuse: ['csrf.token_invalid'],
    clearOnRefusal: false,
  });
  jar.set('__Host-XSRF-TOKEN', 'stale');

  const { response } = await client.POST('/api/auth/sign-out');

  assert.equal(response.status, 204);
  assert.deepEqual(
    sent.map(({ method, token }) => [method, token]),
    [
      ['POST', 'stale'],
      ['GET', null],
      ['POST', 'token-1'],
    ],
  );
});

test('the retry keeps what other middlewares added, and they see only its response', async () => {
  const { client, jar, sent } = fakeBrowser({ refuse: ['csrf.token_invalid'] });
  jar.set('__Host-XSRF-TOKEN', 'stale');
  const seen = [];
  client.use({
    onRequest: ({ request }) => {
      request.headers.set('Idempotency-Key', 'key-1');
      return request;
    },
    onResponse: ({ response }) => {
      seen.push(response.status);
    },
  });

  await client.POST('/api/auth/sign-out');

  assert.deepEqual(
    sent.filter(({ method }) => method === 'POST').map(({ token, key }) => [token, key]),
    [
      ['stale', 'key-1'],
      ['token-1', 'key-1'],
    ],
  );
  assert.deepEqual(seen, [204]);
});

test('a second token refusal is returned, not retried again', async () => {
  const { client, jar, sent } = fakeBrowser({
    refuse: ['csrf.token_invalid', 'csrf.token_invalid'],
  });
  jar.set('__Host-XSRF-TOKEN', 'stale');

  const { response, error } = await client.POST('/api/auth/sign-out');

  assert.equal(response.status, 403);
  assert.equal(error.code, 'csrf.token_invalid');
  assert.equal(sent.filter(({ method }) => method === 'POST').length, 2);
});

test('a refusal for the origin is returned without a retry', async () => {
  const { client, jar, sent } = fakeBrowser({ refuse: ['csrf.origin_refused'] });
  jar.set('__Host-XSRF-TOKEN', 'fine');

  const { response, error } = await client.POST('/api/auth/sign-out');

  assert.equal(response.status, 403);
  assert.equal(error.code, 'csrf.origin_refused');
  assert.equal(sent.length, 1);
});

test('writes sent together share one token fetch', async () => {
  const { client, sent } = fakeBrowser();

  await Promise.all([client.POST('/api/auth/sign-out'), client.DELETE('/api/backoffice/probe')]);

  assert.equal(sent.filter(({ path }) => path === '/api/auth/csrf-token').length, 1);
  assert.ok(
    sent.filter(({ method }) => method !== 'GET').every(({ token }) => token === 'token-1'),
  );
});

test('a refused token request is the answer to every write that waited for it', async () => {
  const { client, sent } = fakeBrowser({
    tokenProblem: { status: 429, code: 'request.rate_limited' },
  });

  const answers = await Promise.all([
    client.POST('/api/auth/sign-out'),
    client.DELETE('/api/backoffice/probe'),
  ]);

  assert.deepEqual(
    answers.map(({ response, error }) => [response.status, error.code]),
    [
      [429, 'request.rate_limited'],
      [429, 'request.rate_limited'],
    ],
  );
  assert.equal(sent.length, 1);
});

test('the admin host fetches its token from its own path', async () => {
  const { client, sent } = fakeBrowser({ tokenPath: '/api/platform/auth/csrf-token' });

  await client.POST('/api/platform/auth/demo');

  assert.deepEqual(
    sent.map(({ method, path, token }) => [method, path, token]),
    [
      ['GET', '/api/platform/auth/csrf-token', null],
      ['POST', '/api/platform/auth/demo', 'token-1'],
    ],
  );
});
