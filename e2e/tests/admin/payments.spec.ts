import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees a restaurant’s payment account by market and its store settings', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();

  const payments = page.getByRole('region', { name: 'Payments' });
  await expect(payments.getByText(/acct_demo_us \(test, USD, US\)/)).toBeVisible();
  await expect(payments.getByText('Payments:Stripe:US:SecretKey')).toBeVisible();
  await expect(payments.getByRole('list', { name: 'Store payment settings' })).toBeVisible();
  expect(errors).toEqual([]);
});
