import { expect, type Page, type Response, test } from '@playwright/test';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona, statusFromPage } from '../../support/personas';
import { trackSentRequests } from '../../support/sent-cookies';

const hostA = tenantUrl('smoke-a');
const hostB = tenantUrl('smoke-b');
const signOutA = `${hostA}/api/auth/sign-out`;
const seedHint =
  'Seed the smoke tenants first: see docs/agent-checks.md (Host, cookie and CSRF smoke)';
const antiforgeryCookies = ['__Host-Antiforgery', '__Host-XSRF-TOKEN'];
const hostnameA = new URL(hostA).hostname;
const hostnameB = new URL(hostB).hostname;

/** Opens the tenant's storefront and gets the antiforgery cookies, which needs the tenant to exist. */
async function openWithAntiforgeryCookies(page: Page, origin: string): Promise<void> {
  await page.goto(origin);
  const status = await page.evaluate(async () => (await fetch('/api/auth/csrf-token')).status);
  expect(status, seedHint).toBe(204);
}

/** A same-origin sign-out from the page, with the readable token in the header or none. */
function signOutFromPage(
  page: Page,
  sendToken: boolean,
): Promise<{ status: number; code?: string }> {
  return page.evaluate(async (withToken) => {
    const prefix = '__Host-XSRF-TOKEN=';
    const cookie = document.cookie.split('; ').find((c) => c.startsWith(prefix));
    const headers: Record<string, string> =
      withToken && cookie
        ? { 'X-XSRF-TOKEN': decodeURIComponent(cookie.slice(prefix.length)) }
        : {};
    const response = await fetch('/api/auth/sign-out', { method: 'POST', headers });
    const body = response.status === 204 ? {} : ((await response.json()) as { code?: string });
    return { status: response.status, code: body.code };
  }, sendToken);
}

test('a cookie set on one tenant host is not sent to another', async ({ page, context }) => {
  const sent = await trackSentRequests(page);
  await openWithAntiforgeryCookies(page, hostA);
  const cookiesOnA = (await context.cookies(hostA))
    .filter((cookie) => antiforgeryCookies.includes(cookie.name))
    .map((cookie) => [cookie.name, cookie.domain])
    .sort();
  expect(cookiesOnA).toEqual(antiforgeryCookies.map((name) => [name, hostnameA]));

  await page.goto(hostB);
  const status = await page.evaluate(async () => (await fetch('/api/auth/sessions')).status);
  expect(status, seedHint).toBe(401);

  const sentToB = () => sent().filter((request) => new URL(request.url).origin === hostB);
  await expect.poll(sentToB).toEqual(
    expect.arrayContaining([
      expect.objectContaining({ url: `${hostB}/`, method: 'GET', fetchSite: 'none' }),
      expect.objectContaining({
        url: `${hostB}/api/auth/sessions`,
        method: 'GET',
        fetchSite: 'same-origin',
      }),
    ]),
  );
  const cookiesSentToB = sentToB().flatMap((request) => request.cookies);
  expect(cookiesSentToB.filter((cookie) => cookie.domain !== hostnameB)).toEqual([]);
  const cookiesForB = await context.cookies(hostB);
  expect(cookiesForB.filter((cookie) => cookie.domain !== hostnameB)).toEqual([]);
});

/**
 * With A's cookies in the browser, runs the attack in B's real page and returns A's answer. A document Playwright
 * fulfils itself would count as the public address space, and Chrome's Local Network Access would block its requests.
 * Also checks that Chrome sent A's cookies, as a same-site request: only the server's defences stand in the way.
 */
async function postFromSiblingHost(page: Page, attack: (url: string) => void): Promise<Response> {
  const sent = await trackSentRequests(page);
  await openWithAntiforgeryCookies(page, hostA);
  await page.goto(hostB);

  const answer = page.waitForResponse(signOutA);
  await page.evaluate(attack, signOutA);
  const response = await answer;

  await expect
    .poll(() => sent().filter((request) => request.url === signOutA))
    .toEqual([
      {
        url: signOutA,
        method: 'POST',
        cookies: antiforgeryCookies.map((name) => ({ name, domain: hostnameA })),
        fetchSite: 'same-site',
      },
    ]);
  return response;
}

test('a form post from a sibling tenant host without the antiforgery header is refused', async ({
  page,
}) => {
  const response = await postFromSiblingHost(page, (url) => {
    const form = document.createElement('form');
    form.method = 'post';
    form.action = url;
    document.body.append(form);
    form.submit();
  });

  expect(response.status()).toBe(403);
  expect(await response.json()).toMatchObject({ code: 'csrf.origin_refused' });
});

test('a no-cors fetch from a sibling tenant host without the antiforgery header is refused', async ({
  page,
}) => {
  const response = await postFromSiblingHost(page, (url) => {
    void fetch(url, { method: 'POST', mode: 'no-cors', credentials: 'include' });
  });

  // The page gets an opaque response, so Playwright has no body to read; the form post checks the problem code.
  expect(response.status()).toBe(403);
});

test('on its own host, a POST is refused without the antiforgery header and accepted with it', async ({
  page,
}) => {
  await openWithAntiforgeryCookies(page, hostA);
  expect(await signOutFromPage(page, false)).toEqual({ status: 403, code: 'csrf.token_invalid' });

  // The refusal cleared the readable token, so fetch a new one.
  await page.evaluate(async () => (await fetch('/api/auth/csrf-token')).status);
  expect(await signOutFromPage(page, true)).toEqual({ status: 204, code: undefined });
});

test("a signed-in persona's session cookie is not sent to a sibling tenant host", async ({
  page,
  context,
}) => {
  const signedIn = tenantUrl('harbor-grill');
  const sibling = tenantUrl('sunrise');
  await signInAsPersona(page, 'harbor-grill', 'owner');
  const session = (await context.cookies(signedIn)).find(
    (cookie) => cookie.name === '__Host-session',
  );
  expect(session?.domain).toBe(new URL(signedIn).hostname);

  const sent = await trackSentRequests(page);
  await page.goto(sibling);
  expect(await statusFromPage(page, '/api/auth/sessions')).toBe(401);

  const cookiesSentToSibling = sent()
    .filter((request) => new URL(request.url).origin === sibling)
    .flatMap((request) => request.cookies);
  expect(cookiesSentToSibling.filter((cookie) => cookie.name === '__Host-session')).toEqual([]);
});

test('a sign-out on a sibling tenant host leaves the persona signed in', async ({ page }) => {
  const signedIn = tenantUrl('harbor-grill');
  await signInAsPersona(page, 'harbor-grill', 'owner');

  await openWithAntiforgeryCookies(page, tenantUrl('sunrise'));
  expect(await signOutFromPage(page, true)).toEqual({ status: 204, code: undefined });

  await page.goto(signedIn);
  expect(await statusFromPage(page, '/api/auth/sessions')).toBe(200);
});
