import type { ErrorCode } from './errors';

/** The header the API reads the antiforgery token from (D5.7). */
export const csrfHeader = 'X-XSRF-TOKEN';

type Fetch = (input: Request) => Promise<Response>;

const tokenCookie = '__Host-XSRF-TOKEN';
/** Where a tenant host hands out the token; the admin host has its own (see the platform client). */
export const tenantTokenPath = '/api/auth/csrf-token';
const tokenInvalidCode: ErrorCode = 'csrf.token_invalid';
const safeMethods = new Set(['GET', 'HEAD', 'OPTIONS', 'TRACE']);

/**
 * Wraps the client's fetch so every write carries the antiforgery token. The token belongs to the signed-in user, and
 * the API clears it when that changes, so a missing token is fetched first; a write refused for its token is sent once
 * more with a new one. Working at the fetch level means the retry is the request every middleware built, and
 * middlewares only see its final response.
 */
export function csrfFetch(
  fetch: Fetch = (input) => globalThis.fetch(input),
  tokenPath: string = tenantTokenPath,
): Fetch {
  let fetching: Promise<void> | undefined;

  async function fetchToken(url: string) {
    fetching ??= fetch(new Request(new URL(tokenPath, url)))
      .then((response) => {
        if (!response.ok) {
          throw new Error(`Couldn't get a token for writes: ${response.status}`);
        }
      })
      .finally(() => {
        fetching = undefined;
      });
    await fetching;
  }

  async function withToken(request: Request, renew: boolean) {
    if (renew || readToken() === undefined) {
      await fetchToken(request.url);
    }

    const token = readToken();
    if (token !== undefined) {
      request.headers.set(csrfHeader, token);
    }

    return request;
  }

  return async (request) => {
    if (safeMethods.has(request.method)) {
      return fetch(request);
    }

    const retry = request.clone();
    const response = await fetch(await withToken(request, false));
    if (!(await isTokenRefusal(response))) {
      return response;
    }

    return fetch(await withToken(retry, true));
  };
}

function readToken() {
  const prefix = `${tokenCookie}=`;
  const cookie = (globalThis.document?.cookie ?? '')
    .split('; ')
    .find((entry) => entry.startsWith(prefix));
  return cookie === undefined ? undefined : decodeURIComponent(cookie.slice(prefix.length));
}

async function isTokenRefusal(response: Response) {
  if (response.status !== 403) {
    return false;
  }

  try {
    const problem: unknown = await response.clone().json();
    return (
      typeof problem === 'object' &&
      problem !== null &&
      'code' in problem &&
      problem.code === tokenInvalidCode
    );
  } catch {
    return false;
  }
}
