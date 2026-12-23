import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { orderAndPay, pressOnBoard } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

test('a customer follows an order by its private link until it is handed over', async ({
  page,
  browser,
}) => {
  // Two people take their turns here, a checkout included.
  test.slow();
  const viewport = page.viewportSize();
  const context = await browser.newContext({ viewport });
  const customer = await context.newPage();
  const errors = trackConsoleErrors(customer);
  const number = await orderAndPay(customer);
  const link = customer.url();
  const token = /#token=([\w-]{43})$/.exec(link)?.[1] ?? '';
  expect(token).not.toBe('');

  // Anyone with the link can follow it, on any device.
  const other = await browser.newContext({ viewport });
  const friend = await other.newPage();
  const addresses: string[] = [];
  const pushed: string[] = [];
  friend.on('request', (request) => addresses.push(request.url().split('#')[0] ?? ''));
  friend.on('websocket', (socket) => {
    addresses.push(socket.url());
    socket.on('framereceived', ({ payload }) => pushed.push(String(payload)));
  });
  await friend.goto(link);
  await expect(friend.getByRole('heading', { level: 1 })).toHaveText(`Order ${number} is placed`);
  await expect(friend.getByText('1 × Walnut brownie')).toBeVisible();

  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  for (const [action, title] of [
    [`Start order ${number}`, `Order ${number} is being prepared`],
    [`Mark order ${number} ready`, `Order ${number} is ready`],
    [`Hand over order ${number}`, `Order ${number} is complete`],
  ] as const) {
    await pressOnBoard(page, action);
    for (const follower of [customer, friend]) {
      await expect(follower.getByRole('heading', { level: 1 })).toHaveText(title, {
        timeout: 8_000,
      });
    }
  }

  // It was told, and didn't only read again as it does every 30 seconds.
  expect(pushed.some((message) => message.includes('"status":"completed"'))).toBe(true);
  expect(addresses.join()).not.toContain(token);
  expect(
    await friend.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
  ).toBe(true);
  expect(errors).toEqual([]);
  await context.close();
  await other.close();
});

test('a link with a wrong token shows no order', async ({ page }) => {
  await page.goto(`${tenantUrl('harbor-grill')}/orders#token=${'a'.repeat(43)}`);

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('There’s no order at this link');
  await expect(page.getByRole('link', { name: 'Go to the menu' })).toBeVisible();
});
