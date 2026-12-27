import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('the demo Manager sees the payment account and store settings, read-only', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'manager');

  await page.getByRole('link', { name: 'Payments' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Payments' })).toBeVisible();
  await expect(page.getByText(/payments go to the platform.s test account/)).toBeVisible();
  await expect(page.getByText(/Payments go through Stripe in test mode, in USD/)).toBeVisible();
  await expect(page.getByText(/Your role can.t change payment settings/)).toBeVisible();
  await expect(page.getByLabel(/^Storefront: wallets/).first()).toBeDisabled();
  await expect(page.getByRole('button', { name: /^Save / })).toHaveCount(0);
  expect(errors).toEqual([]);
});
