import { expect, test } from '@playwright/test';
import { trackConsoleErrors, withoutSignedOutCheck } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

const manage = `${tenantUrl('harbor-grill')}/manage`;

test('someone who forgot their password asks for a link from the sign-in page', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await page.goto(`${manage}/sign-in`);

  await page.getByRole('link', { name: 'Forgot your password?' }).click();
  // The sign-in page has an Email field too.
  await expect(page.getByRole('heading', { name: 'Forgot your password?' })).toBeVisible();
  await page.getByLabel('Email').fill('nobody@example.test');
  await page.getByRole('button', { name: 'Email me a link' }).click();

  await expect(page.getByRole('heading', { name: 'Check your email' })).toBeVisible();
  expect(withoutSignedOutCheck(errors, '/api/backoffice/me')).toEqual([]);
});

test('the pages that emailed links open refuse a link that is not valid', async ({ page }) => {
  await page.goto(`${manage}/accept-invite#token=not-a-real-token`);
  await expect(page.getByRole('alert')).toHaveText(/This invite link can't be used/);

  await page.goto(`${manage}/reset-password#token=not-a-real-token`);
  await page.getByLabel('New password').fill('Harbor-2026');
  await page.getByRole('button', { name: 'Set new password' }).click();
  await expect(page.getByRole('alert')).toHaveText(/This reset link can't be used/);
});
