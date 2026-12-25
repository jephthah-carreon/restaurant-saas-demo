import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

// Dishes whose prices no back-office spec changes.
test('a customer adds, changes and removes dishes', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const fits = () =>
    page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    );
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  for (const dish of ['Garden burger', 'Walnut brownie']) {
    await page.getByRole('link', { name: dish, exact: true }).first().click();
    await page
      .getByRole('dialog', { name: dish })
      .getByRole('button', { name: 'Add to cart' })
      .click();
    if (dish === 'Garden burger') {
      await page.getByRole('button', { name: 'No thanks' }).click();
    }

    await expect(page.getByRole('dialog')).toHaveCount(0);
  }

  await page.getByRole('link', { name: 'View cart, 2 items' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Your cart' })).toBeVisible();
  const burger = page.getByRole('listitem').filter({ hasText: 'Garden burger' });
  const items = page.getByRole('definition').first();
  await expect(items).toHaveText('$21.50');
  await burger.getByRole('button', { name: 'One more Garden burger' }).click();
  await expect(burger.getByText('$27.00')).toBeVisible();
  await expect(items).toHaveText('$35.00');
  expect(await fits()).toBe(true);

  await page.reload();
  await expect(items).toHaveText('$35.00');

  await burger.getByRole('button', { name: 'Change choices of Garden burger' }).click();
  const choices = page.getByRole('dialog', { name: 'Garden burger' });
  await choices.getByRole('radio', { name: 'Side salad' }).check();
  await choices.getByRole('button', { name: 'Save choices' }).click();
  await expect(burger.getByText('Side salad')).toBeVisible();
  await page.getByRole('button', { name: 'Remove Garden burger' }).click();
  await expect(burger).toHaveCount(0);
  await expect(items).toHaveText('$8.00');

  // Another store of the restaurant has a cart of its own.
  await page.goto(`${tenantUrl('harbor-grill')}/chicago/cart`);
  await expect(page.getByText('Your cart is empty.')).toBeVisible();
  expect(errors).toEqual([]);
});
