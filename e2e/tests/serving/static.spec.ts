import { expect, test } from '@playwright/test';
import { landingUrl, tenantUrl } from '../../support/hosts';

test.skip(
  process.env.APP_SERVING !== 'static',
  'Caddy serves the built folders only in static mode',
);

test('index.html is revalidated and its hashed assets are cached for a year', async ({ page }) => {
  const entry = await page.goto(landingUrl);
  expect(entry?.headers()['cache-control']).toBe('no-cache');

  const script = await page.locator('script[type="module"][src]').first().getAttribute('src');
  expect(script).toMatch(/^\/assets\//);

  const asset = await page.goto(new URL(script ?? '', landingUrl).href);
  expect(asset?.status()).toBe(200);
  expect(asset?.headers()['cache-control']).toBe('public, max-age=31536000, immutable');
});

test('a missing asset is a 404 without the year-long cache', async ({ page }) => {
  await page.goto(landingUrl);

  // Chrome won't navigate to an empty 404, so fetch it from the page.
  const response = await page.evaluate(async () => {
    const res = await fetch('/assets/missing.js');
    return { status: res.status, cacheControl: res.headers.get('cache-control') ?? '' };
  });

  expect(response.status).toBe(404);
  expect(response.cacheControl).not.toContain('immutable');
});

test('a deep link under /manage/ gets the back office index.html', async ({ page }) => {
  const response = await page.goto(`${tenantUrl('acme')}/manage/orders/42`);

  expect(response?.status()).toBe(200);
  expect(response?.headers()['cache-control']).toBe('no-cache');
  await expect(page).toHaveTitle('Back office');
});
