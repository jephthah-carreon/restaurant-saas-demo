import { HttpError, TimeoutError } from '@microsoft/signalr';
import { expect, test, vi } from 'vitest';
import { ApiHttpClient } from './http-client';

const url = 'https://harbor.demo.localhost/hubs/backoffice/negotiate';

test('a request to the hub carries the token for writes', async () => {
  const cookie = vi.spyOn(document, 'cookie', 'get').mockReturnValue('__Host-XSRF-TOKEN=abc');
  const sent: Request[] = [];
  vi.stubGlobal('fetch', (request: Request) => {
    sent.push(request);
    return Promise.resolve(new Response('{"ok":true}'));
  });

  const response = await new ApiHttpClient().post(url, { content: '' });

  expect(sent[0]?.headers.get('X-XSRF-TOKEN')).toBe('abc');
  expect([response.statusCode, response.content]).toEqual([200, '{"ok":true}']);
  cookie.mockRestore();
});

test('a refusal and a request that takes too long are the errors SignalR knows', async () => {
  vi.stubGlobal('fetch', () => Promise.resolve(new Response(null, { status: 429 })));
  await expect(new ApiHttpClient().get(url)).rejects.toBeInstanceOf(HttpError);

  vi.stubGlobal(
    'fetch',
    (request: Request) =>
      new Promise((_, reject) =>
        request.signal.addEventListener('abort', () => reject(new DOMException('', 'AbortError'))),
      ),
  );
  await expect(new ApiHttpClient().send({ method: 'GET', url, timeout: 5 })).rejects.toBeInstanceOf(
    TimeoutError,
  );
});
