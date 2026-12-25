import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

const reports = [
  { link: 'Sales by day', path: '/reports', table: 'Sales by day' },
  { link: 'Products', path: '/reports/products', table: 'Sales by product' },
  { link: 'Taxes', path: '/reports/taxes', table: 'Taxes' },
  { link: 'Refunds and discounts', path: '/reports/refunds', table: null },
];

test('an owner opens each report for the same period', async ({ page, browser }) => {
  // A checkout comes first.
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  await orderAndPay(await context.newPage());
  await context.close();

  await signInAsPersona(page, 'harbor-grill', 'owner');
  const menu = page.getByRole('navigation', { name: 'Back office' });
  await menu.getByRole('link', { name: 'Reports' }).click();
  await expect(page.getByRole('heading', { name: 'Reports', level: 1 })).toBeVisible();
  await page.getByRole('combobox', { name: 'Period' }).selectOption('Last 7 days');

  for (const { link, path, table } of reports) {
    await page
      .getByRole('navigation', { name: 'Reports' })
      .getByRole('link', { name: link })
      .click();
    await expect(page).toHaveURL(new RegExp(`${path}\\?period=last7Days$`));
    // The first read after a start is slow: the server hasn't run any of it before.
    await expect(page.getByText(/^Includes changes up to/)).toBeVisible({ timeout: 45_000 });
    await expect(page.locator('[aria-busy=true]')).toHaveCount(0);
    if (table) {
      await expect(page.getByRole('table', { name: table }).getByRole('row').last()).toHaveText(
        /^Total.*\$[1-9]/,
      );
    } else {
      await expect(page.getByRole('heading', { name: link })).toBeVisible();
    }

    if (link === 'Products') {
      const whole = page.waitForResponse(/\/reports\/products\?.*combos=whole/);
      await page.getByLabel('Combos').selectOption('As one product');
      expect((await whole).status()).toBe(200);
      await expect(page.locator('[aria-busy=true]')).toHaveCount(0);
      await expect(page.getByRole('table', { name: table! })).toBeVisible();
      await page.getByLabel('Combos').selectOption('As the items in them');
    }

    // Nor is a name squeezed to a few letters a line.
    const name = page.locator('tbody th').first();
    if (await name.count()) {
      expect((await name.boundingBox())!.width).toBeGreaterThan(100);
    }

    // A wide table scrolls by itself, so the page never does.
    expect(
      await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      ),
    ).toBeLessThanOrEqual(0);
  }

  // On paper only the report is left, and says whose it is.
  await page.emulateMedia({ media: 'print' });
  await expect(page.getByText(/^Harbor Grill, /)).toBeVisible();
  await expect(menu).toBeHidden();
  await expect(page.getByRole('combobox', { name: 'Period' })).toBeHidden();
  expect(errors).toEqual([]);
});
