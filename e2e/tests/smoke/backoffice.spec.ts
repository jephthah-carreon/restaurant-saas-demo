import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { tenantUrl } from '../../support/hosts';

test('/manage on a tenant host redirects to the back office hello page', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(`${tenantUrl('acme')}/manage`);

  await expect(page).toHaveURL(`${tenantUrl('acme')}/manage/`);
  await expect(page.getByRole('heading', { level: 1, name: 'Back office' })).toBeVisible();
  await expect(page.getByText(`Hello from ${new URL(page.url()).host}`)).toBeVisible();
  await expectFaviconLoads(page);
  expect(errors).toEqual([]);
});
