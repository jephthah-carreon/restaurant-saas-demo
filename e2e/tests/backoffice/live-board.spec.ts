import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona } from '../../support/personas';

/** Orders one thing for pickup at the store that fixtures/open-store.sql keeps open, and returns the order's number. */
async function orderAndPay(page: Page) {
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
async function pressOnBoard(page: Page, name: string) {
  const button = page.getByRole('button', { name, exact: true });
  await expect(button).toBeEnabled();
  await button.focus();
  await page.keyboard.press('Enter');
}

test('a paid order appears on the open board and is handed over by keyboard', async ({
  page,
  browser,
}) => {
  // Two people take their turns here, a checkout included.
  test.slow();
  const errors = trackConsoleErrors(page);
  const pushed: string[] = [];
  page.on('websocket', (socket) =>
    socket.on('framereceived', ({ payload }) => pushed.push(String(payload))),
  );
  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Orders at Harbor Grill Austin' }),
  ).toBeFocused();
  await expect(page.getByText('Live', { exact: true })).toBeVisible();

  const customer = await browser.newContext();
  const number = await orderAndPay(await customer.newPage());
  await customer.close();

  const card = page
    .getByRole('region', { name: 'New' })
    .getByRole('article', { name: `Order ${number}`, exact: true });
  await expect(card).toBeVisible({ timeout: 8_000 });
  // It was told, and didn't only read again as it does every 30 seconds.
  await expect
    .poll(() => pushed.some((message) => message.includes(`"number":${number},"status":"paid"`)))
    .toBe(true);
  await expect(card.getByText('New', { exact: true })).toBeVisible();
  await expect(card.getByText('1 × Walnut brownie')).toBeVisible();

  for (const [action, column] of [
    [`Start order ${number}`, 'Preparing'],
    [`Mark order ${number} ready`, 'Ready'],
  ] as const) {
    await pressOnBoard(page, action);
    await expect(
      page
        .getByRole('region', { name: column })
        .getByRole('article', { name: `Order ${number}`, exact: true }),
    ).toBeFocused();
  }

  await pressOnBoard(page, `Hand over order ${number}`);
  await expect(page.getByRole('region', { name: 'Ready' })).toBeFocused();
  await expect(page.getByText(`Order ${number} is completed.`)).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );
  expect(errors).toEqual([]);
});
