import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay, pressOnBoard } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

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
