import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

/** What the QR code on table 1 of Harbor Grill Austin says. */
async function linkOnTable(page: Page) {
  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Tables' }).click();
  const [response] = await Promise.all([
    page.waitForResponse(/\/stores\/[^/]+\/tables$/),
    page.getByRole('button', { name: 'Harbor Grill Austin' }).click(),
  ]);
  const { tables } = (await response.json()) as { tables: { name: string; link: string }[] };
  return tables.find(({ name }) => name === '1')?.link ?? '';
}

test('a scanned table code orders dine-in to that table', async ({ page, browser }) => {
  const link = await linkOnTable(page);
  const phone = await browser.newContext();
  const customer = await phone.newPage();
  const errors = trackConsoleErrors(customer);

  await customer.goto(link);
  await expect(customer.getByText('You’re ordering at table 1.')).toBeVisible();
  expect(new URL(customer.url()).hash).toBe('');
  expect(new URL(customer.url()).pathname).toBe('/austin');
  expect(
    await customer.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
  ).toBe(true);

  await orderAndPay(customer, undefined, link);
  const receipt = customer.getByRole('region', { name: 'Receipt' });
  await expect(
    receipt.getByText('Table', { exact: true }).locator('xpath=following-sibling::dd'),
  ).toHaveText('1');
  expect(errors).toEqual([]);

  // Another table's name can't be made up: the code is signed.
  await customer.goto(link.slice(0, -4) + (link.endsWith('AAAA') ? 'BBBB' : 'AAAA'));
  await expect(
    customer.getByRole('heading', { name: 'This table code doesn’t work' }),
  ).toBeVisible();
  await phone.close();
});

test("without a table, dine-in isn't offered", async ({ page }) => {
  await orderAndPay(page);

  await expect(page.getByRole('region', { name: 'Receipt' }).getByText('Table')).toHaveCount(0);
});
