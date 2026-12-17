import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { adminUrl } from '../../support/hosts';

test('the admin host serves the admin sign-in page', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(`${adminUrl}/sign-in`);

  await expect(
    page.getByRole('heading', { level: 1, name: 'Sign in to the admin app' }),
  ).toBeVisible();
  await expectFaviconLoads(page);
  expect(errors.filter((error) => !error.includes('401'))).toEqual([]);
});
