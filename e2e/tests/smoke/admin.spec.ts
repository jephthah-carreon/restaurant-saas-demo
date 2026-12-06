import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { adminUrl } from '../../support/hosts';

test('the admin host shows the admin hello page', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(adminUrl);

  await expect(page.getByRole('heading', { level: 1, name: 'Admin' })).toBeVisible();
  await expect(page.getByText(`Hello from ${new URL(page.url()).host}`)).toBeVisible();
  await expectFaviconLoads(page);
  expect(errors).toEqual([]);
});
