import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

test('a customer orders a burger meal with no pickles', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const fits = () =>
    page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    );
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Harbor burger meal', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Harbor burger meal' });
  await expect(dialog.getByRole('status')).toContainText('$16.00');
  await dialog.getByRole('checkbox', { name: 'No pickles' }).focus();
  await page.keyboard.press('Space');
  await expect(dialog.getByRole('checkbox', { name: 'No pickles' })).toBeChecked();
  await dialog.getByRole('radio', { name: /^Iced tea/ }).check();
  await expect(dialog.getByRole('group', { name: 'Iced tea: Size' })).toBeVisible();
  expect(await dialog.evaluate((box) => box.scrollWidth <= box.clientWidth)).toBe(true);
  await dialog.getByRole('button', { name: 'Add to cart' }).click();
  await expect(dialog).toHaveCount(0);

  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  const meal = page.getByRole('listitem').filter({ hasText: 'Harbor burger meal' });
  await expect(meal.getByText(/^Harbor burger, .*No pickles/)).toBeVisible();
  await expect(meal.getByText(/^Iced tea, /)).toBeVisible();
  await expect(page.getByRole('definition').first()).toHaveText('$16.00');
  expect(await fits()).toBe(true);
  await page.getByRole('link', { name: 'Go to checkout' }).click();
  const order = page.getByRole('region', { name: 'Your order' });
  await expect(order.getByText('1 × Harbor burger meal')).toBeVisible();
  await expect(order.getByText(/^Harbor burger, .*No pickles/)).toBeVisible();
  expect(await fits()).toBe(true);
  await page.getByRole('button', { name: /^Pay / }).click();
  await expect(page.getByRole('heading', { level: 1, name: /is placed$/ })).toBeVisible({
    timeout: 20_000,
  });
  await expect(page.getByText(/^1 × Harbor burger, .*No pickles/)).toBeVisible();
  await expect(page.getByText(/^1 × Iced tea, /)).toBeVisible();
  expect(errors).toEqual([]);
});
