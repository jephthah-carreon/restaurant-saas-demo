import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

const fitsTheScreen = (page: Page) =>
  page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth);

test('a customer chooses a store and sees its menu', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await page.goto(tenantUrl('harbor-grill'));
  await expect(page.getByRole('heading', { level: 1, name: 'Choose a store' })).toBeVisible();
  expect(await fitsTheScreen(page)).toBe(true);

  await page.getByRole('link', { name: 'Harbor Grill Chicago' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Harbor Grill Chicago' })).toBeVisible();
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

test('a restaurant with one store opens on its menu', async ({ page }) => {
  await page.goto(tenantUrl('sunrise'));

  await page.waitForURL(`${tenantUrl('sunrise')}/sydney`);
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sunrise Noodle Bar Sydney' }),
  ).toBeVisible();
  await expect(page.getByRole('link', { name: 'Change store' })).toHaveCount(0);
});
