import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

const fitsTheScreen = async (page: Page) =>
  (await page.evaluate(() => document.documentElement.scrollWidth)) <=
  (page.viewportSize()?.width ?? 0);

test('a customer chooses a store and sees its menu', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await page.goto(tenantUrl('harbor-grill'));
  await expect(page.getByRole('heading', { level: 1, name: 'Choose a store' })).toBeVisible();
  expect(await fitsTheScreen(page)).toBe(true);

  await page.getByRole('link', { name: 'Harbor Grill Austin' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Harbor Grill Austin' })).toBeVisible();
  const mains = page.getByRole('region', { name: 'Mains' });
  const salad = mains.getByRole('listitem').filter({ hasText: 'Caesar salad' });
  await expect(salad.getByText('$12.00')).toBeVisible();
  await page.getByRole('link', { name: 'Desserts' }).click();
  await expect(page.getByRole('heading', { level: 2, name: 'Desserts' })).toBeInViewport();
  const brownie = page.getByRole('listitem').filter({ hasText: 'Walnut brownie' });
  await expect(brownie.getByText('Vegetarian · Contains nuts')).toBeVisible();
  await expect
    .poll(() => brownie.locator('img').evaluate((image: HTMLImageElement) => image.naturalWidth))
    .toBeGreaterThan(0);
  expect(await fitsTheScreen(page)).toBe(true);
  expect(errors).toEqual([]);
});

test('a customer chooses extras and sees the price change', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page
    .getByRole('region', { name: 'Burgers' })
    .getByRole('link', { name: 'Harbor burger' })
    .click();

  const dish = page.getByRole('dialog', { name: 'Harbor burger' });
  await expect(dish.getByRole('status')).toHaveText('$14.50 before tax');
  await dish.getByRole('radio', { name: 'Side salad' }).check();
  await dish.getByRole('checkbox', { name: 'Smoked bacon' }).check();
  await expect(dish.getByRole('status')).toHaveText('$18.50 before tax');
  expect(await fitsTheScreen(page)).toBe(true);
  // Playwright only presses what nothing covers.
  await dish.getByRole('button', { name: 'Close' }).click({ trial: true });

  // The option with focus is never behind the total.
  await dish.getByRole('radio', { name: 'Side salad' }).focus();
  const last = dish.getByRole('checkbox').last();
  for (let presses = 0; presses < 20; presses++) {
    if (await last.evaluate((option) => option === document.activeElement)) {
      break;
    }

    await page.keyboard.press('Tab');
  }

  await expect(last).toBeFocused();
  const option = await last.boundingBox();
  const total = await dish.getByRole('status').boundingBox();
  expect((option?.y ?? 0) + (option?.height ?? 0)).toBeLessThanOrEqual(total?.y ?? 0);

  await page.goBack();
  await expect(dish).toHaveCount(0);
  await expect(page.getByRole('heading', { level: 1, name: 'Harbor Grill Austin' })).toBeVisible();
  expect(errors).toEqual([]);
});

test('a restaurant with one store opens on its menu', async ({ page }) => {
  await page.goto(tenantUrl('sunrise'));

  await page.waitForURL(`${tenantUrl('sunrise')}/sydney`);
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sunrise Noodle Bar Sydney' }),
  ).toBeVisible();
  await expect(page.getByRole('link', { name: 'Change store' })).toHaveCount(0);
});

test('long names wrap instead of widening the page', async ({ page }) => {
  const long = 'Donaudampfschifffahrtsgesellschaft'.repeat(2);
  await page.goto(tenantUrl('harbor-grill'));
  const menu = await page.evaluate(async () => {
    const response = await fetch('/api/storefront/austin/menu');
    return (await response.json()) as {
      restaurantName: string;
      store: { name: string };
      categories: { name: string }[];
      items: { name: string }[];
    };
  });
  menu.restaurantName = menu.store.name = long;
  for (const named of [...menu.categories, ...menu.items]) {
    named.name = long;
  }

  await page.route('**/api/storefront/austin/menu', (route) => route.fulfill({ json: menu }));
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);

  await expect(page.getByRole('heading', { level: 1, name: long })).toBeVisible();
  expect(await fitsTheScreen(page)).toBe(true);
});
