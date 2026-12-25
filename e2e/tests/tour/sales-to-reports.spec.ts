import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay, pressOnBoard } from '../../support/ordering';
import { makeRestaurant } from '../../support/own-restaurant';

/** "$1,204.50", or "-$3.00", in cents, so sums can't be off by a fraction. */
const cents = (text: string) => Math.round(Number(text.replace(/[^\d.-]/g, '')) * 100);
const dollars = (amount: number) =>
  (amount / 100).toLocaleString('en-US', { style: 'currency', currency: 'USD' });

/** The first time a server answers a report is slow. */
const firstRead = { timeout: 45_000 };

/** What the customer paid, from their receipt. */
async function receiptOf(customer: Page) {
  const receipt = customer.getByRole('region', { name: 'Receipt' });
  const amounts = await receipt
    .locator('dt')
    .evaluateAll((names) =>
      names.map((name) => [name.textContent, name.nextElementSibling?.textContent ?? ''] as const),
    );
  const total = amounts.find(([name]) => name === 'Total')![1];
  const taxes = amounts.filter(([name]) => / tax$/i.test(name));
  expect(taxes.length).toBeGreaterThan(0);
  return { total: cents(total), tax: taxes.reduce((sum, [, amount]) => sum + cents(amount), 0) };
}

test('what customers pay and get back is what the dashboard and every report say, to the cent', async ({
  page,
}, testInfo) => {
  // Its own restaurant has no other sales, so each figure is known.
  test.skip(testInfo.project.name !== 'desktop');
  test.setTimeout(240_000);
  const restaurant = await makeRestaurant(page, 'Ledger Bistro');
  const customer = await restaurant.open('storefront');
  const menuUrl = customer.url();
  await orderAndPay(customer, undefined, menuUrl);
  const first = await receiptOf(customer);
  const number = await orderAndPay(
    customer,
    { tenant: 'harbor-grill', slug: 'main', item: 'Walnut brownie', extra: 'Canned cola' },
    menuUrl,
  );
  const second = await receiptOf(customer);
  const sold = {
    orders: 2,
    collected: first.total + second.total,
    tax: first.tax + second.tax,
  };

  const backOffice = await restaurant.open('back office');
  const errors = trackConsoleErrors(backOffice);
  const menu = backOffice.getByRole('navigation', { name: 'Back office' });
  const figure = (name: string) =>
    backOffice
      .getByRole('region', { name: 'Key figures' })
      .locator('div')
      .filter({ has: backOffice.getByText(name, { exact: true }) })
      .locator('dd')
      .first();
  /** Answers are kept for half a minute, and the server is slow the first time. */
  const dashboardSays = async ({ orders, collected, tax }: typeof sold) => {
    await expect(async () => {
      await backOffice.reload();
      await expect(figure('Net sales')).toHaveText(dollars(collected - tax), { timeout: 4_000 });
    }).toPass({ timeout: 90_000 });
    await expect(figure('Orders')).toHaveText(String(orders));
    await expect(figure('Total collected')).toHaveText(dollars(collected));
    await expect(backOffice.getByRole('region', { name: 'Tax' })).toContainText(dollars(tax));
  };
  await menu.getByRole('link', { name: 'Home' }).click();
  await dashboardSays(sold);

  await menu.getByRole('link', { name: 'Orders', exact: true }).click();
  await pressOnBoard(backOffice, `Start order ${number}`);
  await backOffice.getByRole('link', { name: 'All orders' }).click();
  await backOffice.getByRole('button', { name: `Order ${number}`, exact: true }).click();
  const order = backOffice.getByRole('dialog', { name: `Order ${number}` });
  await order.getByRole('button', { name: 'Give money back' }).click();
  await order.getByRole('radio', { name: 'Some items' }).check();
  await order.getByLabel('Walnut brownie').selectOption('1');
  await order.getByLabel('Why').selectOption('Late');
  await order.getByRole('button', { name: 'See what goes back' }).click();
  const plan = order.getByRole('region', { name: 'This goes back' });
  const amountOf = async (name: string | RegExp) =>
    cents((await plan.getByText(name).locator('xpath=following-sibling::dd[1]').textContent())!);
  const back = {
    total: await amountOf('1 × Walnut brownie'),
    tax: await amountOf('Tax in it'),
  };
  await plan.getByRole('button', { name: `Give back ${dollars(back.total)}` }).click();
  await expect(order.getByText(/went back to the customer/)).toBeVisible({ timeout: 20_000 });
  await backOffice.keyboard.press('Escape');

  const left = {
    orders: 2,
    collected: sold.collected - back.total,
    tax: sold.tax - back.tax,
  };
  await menu.getByRole('link', { name: 'Home' }).click();
  await dashboardSays(left);
  // Its number is what is left, where the report below has sold and returned apart.
  const brownie = backOffice
    .getByRole('table', { name: 'Top products' })
    .getByRole('row', { name: /Walnut brownie/ })
    .getByRole('cell');
  // It is an answer of its own, so it can be older than the figures above.
  await expect(async () => {
    await backOffice.reload();
    await expect(brownie).toHaveText(['0', '$0.00'], { timeout: 4_000 });
  }).toPass({ timeout: 90_000 });

  await menu.getByRole('link', { name: 'Reports' }).click();
  const net = dollars(left.collected - left.tax);
  const totals = (table: string) =>
    backOffice.getByRole('table', { name: table }).locator('tfoot').getByRole('cell');
  const openReport = (name: string) =>
    backOffice.getByRole('navigation', { name: 'Reports' }).getByRole('link', { name }).click();
  const refunded = dollars(back.total - back.tax);
  const gross = dollars(sold.collected - sold.tax);
  // Orders, gross sales, discounts, refunds, net sales, tax, tips, fees, total collected.
  await expect(totals('Sales by day')).toHaveText(
    [
      '2',
      gross,
      '$0.00',
      refunded,
      net,
      dollars(left.tax),
      '$0.00',
      '$0.00',
      dollars(left.collected),
    ],
    firstRead,
  );
  await openReport('Products');
  // Sold, returned, gross sales, discounts, refunds, net sales.
  await expect(totals('Sales by product')).toHaveText(
    ['3', '1', gross, '$0.00', refunded, net],
    firstRead,
  );
  await openReport('Taxes');
  // Taxable sales, collected, given back, left.
  await expect(totals('Taxes')).toHaveText(
    ['–', dollars(sold.tax), dollars(back.tax), dollars(left.tax)],
    firstRead,
  );
  await openReport('Refunds and discounts');
  // Times, items, fees, tax, tips, total.
  await expect(totals('Refunds by reason')).toHaveText(
    ['1', refunded, '$0.00', dollars(back.tax), '$0.00', dollars(back.total)],
    firstRead,
  );

  expect(errors).toEqual([]);
  await backOffice.close();
  await customer.close();
  await restaurant.giveBack();
});
