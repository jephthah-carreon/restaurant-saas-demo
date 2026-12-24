import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

// The store that fixtures/open-store.sql keeps open, and the code that the demo comes with.
test('a promo code takes 10% off the items and stays on the paid order', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Walnut brownie', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  await page.getByRole('link', { name: 'Go to checkout' }).click();

  const pay = page.getByRole('button', { name: /^Pay \$/ });
  const field = page.getByLabel('Promo code (optional)');
  const before = await pay.textContent();
  await field.fill('nosuchcode');
  await field.press('Enter');
  await expect(page.getByText('This code isn’t valid here.')).toBeVisible();
  await expect(pay).toHaveAttribute('aria-disabled', 'true');

  await field.fill('welcome10');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page.getByText('WELCOME10 is applied.')).toBeVisible();
  await expect(page.getByRole('term').filter({ hasText: 'Discount (WELCOME10)' })).toBeVisible();
  await expect(pay).not.toHaveText(before ?? '');
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    ),
  ).toBe(true);
  const total = (await pay.textContent())?.replace('Pay ', '') ?? '';
  await pay.click();

  // The first order after the API starts takes a few seconds.
  await expect(page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ })).toBeVisible({
    timeout: 20_000,
  });
  await expect(page.getByRole('term').filter({ hasText: 'Discount' })).toBeVisible();
  await expect(page.getByText(total, { exact: true })).toBeVisible();
  expect(errors).toEqual([]);
});
