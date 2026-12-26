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
 * more with a new one. When the token itself is refused, that refusal is the write's response. Working at the fetch level means the retry is the request every middleware built, and
 * middlewares only see its final response.
 */
export function csrfFetch(
  fetch: Fetch = (input) => globalThis.fetch(input),
  tokenPath: string = tenantTokenPath,
): Fetch {
  let fetching: Promise<Response> | undefined;

  async function fetchToken(url: string) {
    fetching ??= fetch(new Request(new URL(tokenPath, url))).finally(() => {
      fetching = undefined;
    });
    return (await fetching).clone();
  }

  async function send(request: Request, renew: boolean) {
    if (renew || readToken() === undefined) {
      const response = await fetchToken(request.url);
      if (!response.ok) {
        return response;
      }
    }

    const token = readToken();
    if (token !== undefined) {
      request.headers.set(csrfHeader, token);
    }

    return fetch(request);
  }

  return async (request) => {
    if (safeMethods.has(request.method)) {
      return fetch(request);
    }

    const retry = request.clone();
    const response = await send(request, false);
    if (!(await isTokenRefusal(response))) {
      return response;
    }

    return send(retry, true);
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
