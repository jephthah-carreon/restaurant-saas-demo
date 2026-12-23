import { expect, type Page } from '@playwright/test';
import { tenantUrl } from './hosts';

/** Orders one thing for pickup at the store that fixtures/open-store.sql keeps open, and returns the order's number. */
export async function orderAndPay(page: Page) {
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Walnut brownie', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  await page.getByRole('link', { name: 'Go to checkout' }).click();
  await page.getByRole('radio', { name: /approved/ }).check();
  await page.getByRole('button', { name: /^Pay \$/ }).click();
  const heading = page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ });
  await expect(heading).toBeVisible({ timeout: 20_000 });
  return /\d+/.exec((await heading.textContent()) ?? '')?.[0] ?? '';
}

/** Presses a button by keyboard once the move before it is done, since the board holds its buttons until then. */
export async function pressOnBoard(page: Page, name: string) {
  const button = page.getByRole('button', { name, exact: true });
  await expect(button).toBeEnabled();
  await button.focus();
  await page.keyboard.press('Enter');
}
