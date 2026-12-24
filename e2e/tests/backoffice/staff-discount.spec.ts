import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona } from '../../support/personas';

test('staff take something off an unpaid order and its customer pays the new total', async ({
  page,
  browser,
}) => {
  // Two people take their turns here, a checkout included.
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  const customer = await context.newPage();
  await customer.goto(`${tenantUrl('harbor-grill')}/austin`);
  await customer.getByRole('link', { name: 'Walnut brownie', exact: true }).first().click();
  await customer.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await customer.getByRole('link', { name: 'View cart, 1 item' }).click();
  await customer.getByRole('link', { name: 'Go to checkout' }).click();
  await customer.getByRole('radio', { name: /declined/ }).check();
  const pay = customer.getByRole('button', { name: /^Pay \$/ });
  const before = await pay.textContent();
  const answered = customer.waitForResponse(
    (response) => response.request().method() === 'POST' && response.url().endsWith('/orders'),
  );
  await pay.click();
  const { number } = (await (await answered).json()) as { number: number };
  await expect(customer.getByRole('alert')).toContainText('Nothing was charged.', {
    timeout: 20_000,
  });

  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  await page
    .getByRole('region', { name: 'Waiting for payment' })
    .getByRole('button', { name: `Details of order ${number}`, exact: true })
    .click();
  const details = page.getByRole('dialog', { name: `Order ${number}` });
  await details.getByLabel('Percent off').fill('20');
  await details.getByLabel('Reason').fill('Waited too long');
  await details.getByLabel('Reason').press('Enter');
  await expect(details.getByText(/^The customer now pays \$/)).toBeVisible();
  await expect(details.getByText('Discount (Waited too long)')).toBeVisible();

  // The open checkout hears of it by itself.
  await expect(
    customer.getByRole('heading', { level: 1, name: `Pay order ${number}` }),
  ).toBeFocused({ timeout: 8_000 });
  await expect(
    customer.getByRole('term').filter({ hasText: 'Discount from the store' }),
  ).toBeVisible();
  await expect(pay).not.toHaveText(before ?? '');
  await expect(customer.getByText('Waited too long')).toBeHidden();
  await pay.click();
  await expect(
    customer.getByRole('heading', { level: 1, name: `Order ${number} is placed` }),
  ).toBeVisible();
  await context.close();

  await expect(details.getByLabel('Percent off')).toBeHidden();
  await page.keyboard.press('Escape');
  await page.getByRole('link', { name: 'Audit log' }).click();
  await page.getByLabel('Action').fill('order.discounted');
  await page.getByRole('button', { name: 'Filter' }).click();
  await expect(page.getByText('Reason: Waited too long').first()).toBeVisible();
  expect(errors).toEqual([]);
});
