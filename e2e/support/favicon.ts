import { expect, type Page } from '@playwright/test';

/** Fetches the page's icon link and expects an SVG back, not the SPA's index.html fallback. */
export async function expectFaviconLoads(page: Page) {
  const href = await page.locator('link[rel="icon"]').getAttribute('href');
  expect(href).toBeTruthy();

  const contentType = await page.evaluate(async (url) => {
    const res = await fetch(url);
    return res.ok ? (res.headers.get('content-type') ?? '') : `status ${res.status}`;
  }, href ?? '');

  expect(contentType).toContain('image/svg+xml');
}
