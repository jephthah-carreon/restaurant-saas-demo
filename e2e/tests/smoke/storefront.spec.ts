import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { tenantUrl } from '../../support/hosts';

test('a tenant host shows the storefront hello page', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(tenantUrl('acme'));

  await expect(page.getByRole('heading', { level: 1, name: 'Storefront' })).toBeVisible();
  await expect(page.getByText(`Hello from ${new URL(page.url()).host}`)).toBeVisible();
  await expectFaviconLoads(page);
  expect(errors).toEqual([]);
});
