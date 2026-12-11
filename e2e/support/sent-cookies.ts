import type { Page } from '@playwright/test';

export interface SentCookie {
  name: string;
  domain: string;
}

export interface SentRequest {
  url: string;
  method: string;
  /** The cookies Chrome attached, sorted by name; cookies it held back aren't listed. */
  cookies: SentCookie[];
  fetchSite?: string;
}

interface ExtraInfo {
  url?: string;
  sent: Pick<SentRequest, 'cookies' | 'fetchSite'>;
}

/**
 * Records, from Chrome's own network log, which cookies and which Sec-Fetch-Site each request from the page went out
 * with. Playwright's request headers can leave both out on cross-origin requests. Chromium only.
 */
export async function trackSentRequests(page: Page): Promise<() => SentRequest[]> {
  const cdp = await page.context().newCDPSession(page);
  const hops = new Map<string, Pick<SentRequest, 'url' | 'method'>[]>();
  const extras = new Map<string, ExtraInfo[]>();

  cdp.on('Network.requestWillBeSent', (event) => {
    hops.set(event.requestId, [
      ...(hops.get(event.requestId) ?? []),
      { url: event.request.url, method: event.request.method },
    ]);
  });
  cdp.on('Network.requestWillBeSentExtraInfo', (event) => {
    const { ':scheme': scheme, ':authority': authority, ':path': path } = event.headers;
    extras.set(event.requestId, [
      ...(extras.get(event.requestId) ?? []),
      {
        url: authority && path ? `${scheme ?? 'https'}://${authority}${path}` : undefined,
        sent: {
          cookies: event.associatedCookies
            .filter((cookie) => cookie.blockedReasons.length === 0)
            .map(({ cookie }) => ({ name: cookie.name, domain: cookie.domain }))
            .sort((a, b) => a.name.localeCompare(b.name)),
          fetchSite: event.headers['Sec-Fetch-Site'] ?? event.headers['sec-fetch-site'],
        },
      },
    ]);
  });
  await cdp.send('Network.enable');

  // A redirect keeps the request id, and a hop that never went out (an internal or cached redirect) gets no extra info.
  // Over HTTP/2 the extra info names its URL, so hops pair on it; without that they pair in order.
  return () =>
    [...hops].flatMap(([id, requests]) => {
      const unpaired = [...(extras.get(id) ?? [])];
      return requests.flatMap((request) => {
        const match = unpaired.findIndex((extra) => (extra.url ?? request.url) === request.url);
        const [extra] = match < 0 ? [] : unpaired.splice(match, 1);
        return extra ? [{ ...request, ...extra.sent }] : [];
      });
    });
}
