import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

test('an owner sees what was sold today and chooses another period', async ({ page, browser }) => {
  // A checkout comes first.
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  await orderAndPay(await context.newPage());
  await context.close();

  await signInAsPersona(page, 'harbor-grill', 'owner');
  const figures = page.getByRole('region', { name: 'Key figures' });
  const netSales = figures
    .locator('div')
    .filter({ has: page.getByText('Net sales', { exact: true }) });
  const products = page.getByRole('table', { name: 'Top products' });
  // The first read after a start is slow, and each answer from before the checkout is kept for 30 seconds.
  await expect(async () => {
    await page.reload();
    await expect(netSales.getByText(/^\$[1-9]/)).toBeVisible({ timeout: 15_000 });
    await expect(products.getByRole('row').nth(1)).toContainText('$');
  }).toPass({ timeout: 60_000 });
  await expect(page.getByText(/^Includes changes up to/)).toBeVisible();

  // The chart is read with the keys, and has a table with the same numbers.
  const trend = page.getByRole('region', { name: 'Net sales by hour' });
  await trend.getByRole('application').focus();
  await page.keyboard.press('ArrowRight');
  await expect(trend.getByText(/orders?$/)).toBeVisible();
  await trend.getByText('Show these numbers as a table').click();
  await expect(trend.getByRole('table', { name: 'Net sales by hour' })).toBeVisible();

  await expect(
    page.getByRole('table', { name: 'Sales by source' }).getByRole('row', { name: /^Website/ }),
  ).toBeVisible();
  await page.getByLabel('Order by').selectOption('Number sold, less returned');
  await expect(page.locator('[aria-busy=true]')).toHaveCount(0);
  const sold = (await products.locator('tbody tr td:nth-of-type(1)').allTextContents()).map(Number);
  expect(sold.length).toBeGreaterThan(0);
  expect(sold).toEqual(sold.toSorted((one, other) => other - one));

  const period = page.getByRole('combobox', { name: 'Period' });
  await period.selectOption('Last 7 days');
  await expect(page).toHaveURL(/\?period=last7Days$/);
  await expect(page.getByRole('heading', { name: 'Net sales by day' })).toBeVisible();
  await expect(page.getByRole('table', { name: 'Net sales by hour and weekday' })).toBeVisible();
  await page.reload();
  await expect(period).toHaveValue('last7Days');

  await period.selectOption('Days you choose');
  await page.getByLabel('From').fill('2026-01-01');
  await page.getByLabel('To', { exact: true }).fill('2026-01-31');
  await page.getByRole('button', { name: 'Show' }).click();
  await expect(page.getByText('Jan 1, 2026 to Jan 31, 2026')).toBeVisible();
  await expect(page.getByText(/ompare(d)? with/)).toBeHidden();
  await page.goBack();
  await expect(period).toHaveValue('last7Days');
  await expect(page.getByRole('heading', { name: 'Net sales by day' })).toBeVisible();

  // On a small phone nothing sticks out.
  await page.setViewportSize({ width: 360, height: 740 });
  await expect(netSales).toBeVisible();
  // Names that don't fit under the chart are left out, and the last one still is the last day.
  const days = page.getByRole('region', { name: 'Net sales by day' });
  const lastTick = days
    .locator('svg text')
    .filter({ hasText: /^[A-Z]/ })
    .last();
  await expect(lastTick).toHaveText(/^\w{3} \d+$/);
  await days.getByText('Show these numbers as a table').click();
  await expect(days.getByRole('row').last()).toContainText((await lastTick.textContent())!);
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    ),
  ).toBeLessThanOrEqual(0);
  expect(errors).toEqual([]);
});
