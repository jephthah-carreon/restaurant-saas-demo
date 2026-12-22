import { expect, test } from '@playwright/test';
import { trackConsoleErrors, withoutSignedOutCheck } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { tenantUrl } from '../../support/hosts';

test('/manage on a tenant host asks a signed-out visitor to sign in', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(`${tenantUrl('harbor-grill')}/manage`);

  await page.waitForURL(`${tenantUrl('harbor-grill')}/manage/sign-in?next=%2F`);
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sign in to the back office' }),
  ).toBeVisible();
  await expectFaviconLoads(page);
  expect(withoutSignedOutCheck(errors, '/api/backoffice/me')).toEqual([]);
});
