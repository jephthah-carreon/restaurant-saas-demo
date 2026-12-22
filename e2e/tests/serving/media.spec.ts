import { expect, type Page, test } from '@playwright/test';
import { tenantUrl } from '../../support/hosts';

const media = tenantUrl('media');

/** Answers what the image host sent. Chrome won't show an empty 404, but the response still arrives. */
async function open(page: Page, path: string) {
  const answered = page.waitForResponse(media + path);
  await page.goto(media + path).catch(() => undefined);
  return answered;
}

test('a preset image is cached for a year and can load nothing itself', async ({ page }) => {
  const response = await open(page, '/presets/v1/burger.svg');

  expect(response.status()).toBe(200);
  expect(response.headers()).toMatchObject({
    'content-type': 'image/svg+xml',
    'cache-control': 'public, max-age=31536000, immutable',
    'content-security-policy': "default-src 'none'",
    'x-content-type-options': 'nosniff',
  });
});

for (const path of ['/presets/v1/missing.svg', '/presets/v1/', '/missing.webp', '/']) {
  test(`the image host has nothing at ${path}`, async ({ page }) => {
    const response = await open(page, path);

    expect(response.status()).toBe(404);
    expect(response.headers()['cache-control'] ?? '').not.toContain('immutable');
  });
}
