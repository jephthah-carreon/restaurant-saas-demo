import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

// The store that fixtures/open-store.sql keeps open.
test('a customer orders from the menu, is declined once and pays', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const orders: string[] = [];
  page.on('request', (request) => {
    if (request.method() === 'POST' && request.url().endsWith('/orders')) {
      orders.push(request.url());
    }
  });
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Walnut brownie', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  await page.getByRole('link', { name: 'Go to checkout' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Checkout' })).toBeFocused();
  await expect(page.getByText('Demo: don’t enter real details.')).toBeVisible();
  await expect(page.getByLabel('Email')).toHaveValue(/@example\.test$/);

  const pay = page.getByRole('button', { name: /^Pay \$/ });
  const pickupTotal = await pay.textContent();
  await page.getByRole('radio', { name: 'Delivery' }).check();
  await expect(page.getByLabel('Street address')).not.toHaveValue('');
  await expect(pay).not.toHaveText(pickupTotal ?? '');
  await page.getByRole('radio', { name: '20%' }).check();
  await expect(page.getByRole('term').filter({ hasText: 'Tip' })).toBeVisible();
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    ),
  ).toBe(true);

  await page.getByRole('radio', { name: /declined/ }).check();
  await pay.click();
  // The first order after the API starts takes a few seconds.
  await expect(page.getByRole('alert')).toContainText('Nothing was charged.', { timeout: 20_000 });
  await page.getByRole('radio', { name: /approved/ }).check();
  await pay.click();

  await expect(
    page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ }),
  ).toBeFocused();
  expect(orders).toHaveLength(1);
  await expect(page).toHaveURL(/\/orders#token=[\w-]{43}$/);
  await page.reload();
  await expect(
    page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ }),
  ).toBeVisible();
  await page.goto(`${tenantUrl('harbor-grill')}/austin/cart`);
  await expect(page.getByText('Your cart is empty.')).toBeVisible();
  expect(errors).toEqual([]);
});
