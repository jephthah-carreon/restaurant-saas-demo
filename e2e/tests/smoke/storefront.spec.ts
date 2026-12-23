import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { tenantUrl } from '../../support/hosts';

test('a tenant host shows the storefront', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(tenantUrl('harbor-grill'));

  await expect(page.getByRole('heading', { level: 1, name: 'Choose a store' })).toBeVisible();
  await expect(page).toHaveTitle('Stores · Harbor Grill');
  await expectFaviconLoads(page);
  expect(errors).toEqual([]);
});

test('a host without a restaurant says so', async ({ page }) => {
  await page.goto(tenantUrl('acme'));

  await expect(
    page.getByRole('heading', { level: 1, name: "There's no restaurant at this address" }),
  ).toBeVisible();
});
