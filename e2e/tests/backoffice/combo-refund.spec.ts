import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona } from '../../support/personas';

// 16.00 with 8.25% tax is 17.32: 14.56 for the burger and 2.76 for the cola, by what each costs alone.
test('a meal with no pickles is ordered, taxed and given back to the cent', async ({
  page,
  browser,
}) => {
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  const customer = await context.newPage();
  await customer.goto(`${tenantUrl('harbor-grill')}/austin`);
  await customer.getByRole('link', { name: 'Harbor burger meal', exact: true }).click();
  const meal = customer.getByRole('dialog', { name: 'Harbor burger meal' });
  await meal.getByRole('checkbox', { name: 'No pickles' }).check();
  await meal.getByRole('button', { name: 'Add to cart' }).click();
  await customer.getByRole('link', { name: 'View cart, 1 item' }).click();
  await customer.getByRole('link', { name: 'Go to checkout' }).click();
  await customer.getByRole('button', { name: 'Pay $17.32' }).click();
  const placed = customer.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ });
  await expect(placed).toBeVisible({ timeout: 20_000 });
  const number = /\d+/.exec((await placed.textContent()) ?? '')![0];

  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  // Numbers start again every day, and the newest order comes last.
  const card = page.getByRole('article', { name: `Order ${number}`, exact: true }).last();
  await expect(card.getByText('1 × Harbor burger meal')).toBeVisible();
  await expect(card.getByText(/No pickles/)).toBeVisible();
  await card.getByRole('button', { name: `Details of order ${number}` }).click();
  const details = page.getByRole('dialog', { name: `Order ${number}` });

  async function giveBack(item: string, amount: string) {
    await details.getByRole('button', { name: 'Give money back' }).click();
    await details.getByRole('radio', { name: 'Some items' }).check();
    await details.getByLabel(item, { exact: true }).selectOption('1');
    await details.getByLabel('Why').selectOption('Wrong item');
    await details.getByRole('button', { name: 'See what goes back' }).click();
    await details.getByRole('button', { name: `Give back ${amount}` }).click();
    await expect(details.getByText(`${amount} went back to the customer.`)).toBeVisible({
      timeout: 20_000,
    });
  }

  await giveBack('Canned cola (from Harbor burger meal)', '$2.76');
  await giveBack('Harbor burger meal', '$14.56');
  await expect(details.getByRole('button', { name: 'Give money back' })).toHaveCount(0);
  const width = await page.evaluate(() => document.documentElement.scrollWidth);
  expect(width).toBeLessThanOrEqual(page.viewportSize()?.width ?? 0);

  // Off the live board, for the next run.
  await details.getByRole('button', { name: 'Cancel this order' }).click();
  await details.getByLabel('Why').selectOption('Wrong item');
  await details.getByRole('button', { name: 'Next' }).click();
  await details.getByRole('button', { name: 'Cancel the order' }).click();
  await expect(details.getByText('The order is cancelled.')).toBeVisible();
  await context.close();
  expect(errors).toEqual([]);
});
