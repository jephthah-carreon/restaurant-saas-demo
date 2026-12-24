import { expect, type Page } from '@playwright/test';
import { tenantUrl } from './hosts';
import type { SeededTenant } from './personas';

interface Order {
  tenant: SeededTenant;
  slug: string;
  item: string;
  /** A second dish for the same cart. */
  extra?: string;
}

const austin: Order = { tenant: 'harbor-grill', slug: 'austin', item: 'Walnut brownie' };
export const sydney: Order = { tenant: 'sunrise', slug: 'sydney', item: 'Edamame' };

/**
 * Orders at a store that fixtures/open-store.sql keeps open, and returns the order's number. It is for pickup, unless `from` is the link on a table of that store.
 */
export async function orderAndPay(
  page: Page,
  { tenant, slug, item, extra }: Order = austin,
  from = `${tenantUrl(tenant)}/${slug}`,
) {
  await page.goto(from);
  const dishes = extra ? [item, extra] : [item];
  for (const dish of dishes) {
    await page.getByRole('link', { name: dish, exact: true }).first().click();
    await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  }
  await page
    .getByRole('link', { name: extra ? 'View cart, 2 items' : 'View cart, 1 item' })
    .click();
  await page.getByRole('link', { name: 'Go to checkout' }).click();
  await page.getByRole('radio', { name: /approved/ }).check();
  await page.getByRole('button', { name: /^Pay \$/ }).click();
  const heading = page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ });
  await expect(heading).toBeVisible({ timeout: 20_000 });
  return /\d+/.exec((await heading.textContent()) ?? '')?.[0] ?? '';
}

/** Orders at Austin with a card that is declined, and returns the order's number. */
export async function placeUnpaid(page: Page) {
  await page.goto(`${tenantUrl(austin.tenant)}/${austin.slug}`);
  await page.getByRole('link', { name: austin.item, exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  await page.getByRole('link', { name: 'Go to checkout' }).click();
  await page.getByRole('radio', { name: /declined/ }).check();
  const answered = page.waitForResponse(
    (response) => response.request().method() === 'POST' && response.url().endsWith('/orders'),
  );
  await page.getByRole('button', { name: /^Pay \$/ }).click();
  const { number } = (await (await answered).json()) as { number: number };
  await expect(page.getByRole('alert')).toContainText('Nothing was charged.', { timeout: 20_000 });
  return number;
}

/** Presses a button by keyboard once the move before it is done, since the board holds its buttons until then. */
export async function pressOnBoard(page: Page, name: string) {
  const button = page.getByRole('button', { name, exact: true });
  await expect(button).toBeEnabled();
  await button.focus();
  await page.keyboard.press('Enter');
}
