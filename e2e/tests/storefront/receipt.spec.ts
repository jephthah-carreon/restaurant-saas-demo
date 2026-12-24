import { expect, test, type Locator } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay, sydney } from '../../support/ordering';

const value = (receipt: Locator, label: string) =>
  receipt.getByText(label, { exact: true }).locator('xpath=following-sibling::dd');

test('an Australian receipt is a tax invoice with the ABN and the GST', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const number = await orderAndPay(page, sydney);

  const receipt = page.getByRole('region', { name: 'Tax invoice' });
  await expect(value(receipt, 'Order')).toHaveText(number);
  await expect(value(receipt, 'ABN')).toHaveText('00 000 000 000');
  // The surcharge that fixtures/open-store.sql gives Sydney today.
  await expect(value(receipt, 'Holiday surcharge (10%)')).toHaveText('$0.70');
  await expect(value(receipt, 'Includes GST')).toHaveText('$0.70');
  await expect(value(receipt, 'Total')).toHaveText('$7.70');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );

  // On paper it is the receipt alone.
  await page.emulateMedia({ media: 'print' });
  await expect(receipt).toBeVisible();
  await expect(receipt.getByRole('button', { name: 'Print' })).toBeHidden();
  await expect(page.getByRole('list', { name: 'Steps' })).toBeHidden();
  expect(errors).toEqual([]);
});

test('a US receipt lists its tax and shows no tax number', async ({ page }) => {
  await orderAndPay(page);

  const receipt = page.getByRole('region', { name: 'Receipt' });
  await expect(value(receipt, 'Texas sales tax')).toHaveText(/^\$0\.\d\d$/);
  await expect(receipt.getByText('ABN')).toHaveCount(0);
});
