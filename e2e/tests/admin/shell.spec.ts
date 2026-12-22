import { expect, test } from '@playwright/test';
import { trackConsoleErrors, withoutSignedOutCheck } from '../../support/console';
import { adminUrl } from '../../support/hosts';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin lands on the tenant list and can sign out', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);

  await expect(page.getByRole('heading', { level: 1, name: 'Tenants' })).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'Admin' })).toContainText(/Demo admin #\d{4}/);
  await expect(page.getByRole('cell', { name: 'harbor-grill' })).toBeVisible();
  expect(errors).toEqual([]);

  await page.getByRole('button', { name: 'Sign out' }).click();

  await page.waitForURL(`${adminUrl}/sign-in?next=%2F`);
  await page.reload();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sign in to the admin app' }),
  ).toBeVisible();
});

test('a signed-out visitor is sent to sign-in and keeps where they were going', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await page.goto(adminUrl);

  await page.waitForURL(`${adminUrl}/sign-in?next=%2F`);
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sign in to the admin app' }),
  ).toBeVisible();
  expect(withoutSignedOutCheck(errors, '/api/platform/auth/session')).toEqual([]);
});
