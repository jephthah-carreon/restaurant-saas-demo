import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

test('staff look an order up, give a part of it back and then cancel it with the rest', async ({
  page,
  browser,
}) => {
  // Two people take their turns here, a checkout included.
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  const customer = await context.newPage();
  const number = await orderAndPay(customer);

  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  await page.getByRole('link', { name: 'All orders' }).click();
  await page.getByLabel('Order number or customer').fill(`#${number}`);
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(page.getByRole('status').filter({ hasText: /order/ })).toBeVisible();
  // The number starts again every day, and the newest order comes first.
  await page
    .getByRole('button', { name: `Order ${number}`, exact: true })
    .first()
    .click();

  const details = page.getByRole('dialog', { name: `Order ${number}` });
  await details.getByRole('button', { name: 'Give money back' }).click();
  await details.getByRole('radio', { name: 'An amount' }).check();
  await details.getByLabel('Amount (USD)').fill('2');
  await details.getByLabel('Why').selectOption('Late');
  await details.getByRole('button', { name: 'See what goes back' }).click();
  await expect(details.getByRole('heading', { name: 'This goes back' })).toBeFocused();
  await expect(details.getByText('$0.15')).toBeVisible();
  await expect(details.getByText('Money given back')).toBeHidden();
  await details.getByRole('button', { name: 'Give back $2.00' }).click();
  // The first refund after a start is slow: the server hasn't run any of it before.
  await expect(details.getByText('$2.00 went back to the customer.')).toBeVisible({
    timeout: 20_000,
  });
  const refunds = details.getByRole('list', { name: 'Money given back' }).getByRole('listitem');
  await expect(refunds).toHaveCount(1);
  await expect(refunds).toContainText('Given back');

  await details.getByRole('button', { name: 'Give money back' }).click();
  await details.getByRole('checkbox', { name: 'Cancel the order too' }).check();
  await details.getByLabel('Why').selectOption('Sold out');
  await details.getByRole('button', { name: 'See what goes back' }).click();
  await details.getByRole('button', { name: /^Cancel the order and give back \$/ }).click();
  await expect(details.getByText(/^The order is cancelled\. \$[\d.]+ went back/)).toBeVisible();
  await expect(refunds).toHaveCount(2);

  await expect(
    customer.getByRole('heading', { level: 1, name: `Order ${number} is cancelled` }),
  ).toBeVisible({ timeout: 20_000 });
  await context.close();
  await page.keyboard.press('Escape');
  await expect(
    page
      .getByRole('row')
      .filter({ hasText: `#${number}` })
      .first(),
  ).toContainText('Refunded');
  expect(errors).toEqual([]);
});
