import { expect, test } from '@playwright/test';
import { adminUrl, landingUrl, tenantUrl } from '../../support/hosts';

const tenant = tenantUrl('harbor-grill');

for (const [name, url, referrer] of [
  ['landing', `${landingUrl}/`, 'strict-origin-when-cross-origin'],
  ['admin', `${adminUrl}/`, 'strict-origin-when-cross-origin'],
  ['back office', `${tenant}/manage/`, 'strict-origin-when-cross-origin'],
  // Its addresses can hold an order's token.
  ['storefront', `${tenant}/`, 'no-referrer'],
] as const) {
  test(`no site can frame the ${name} app or guess its file types`, async ({ page }) => {
    const response = await page.goto(url);

    expect(response?.headers()).toMatchObject({
      'content-security-policy': "frame-ancestors 'none'",
      'x-content-type-options': 'nosniff',
      'referrer-policy': referrer,
    });
  });
}
