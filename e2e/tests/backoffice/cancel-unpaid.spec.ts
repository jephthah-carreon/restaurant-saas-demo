import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { placeUnpaid } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

test('staff cancel an order nobody paid', async ({ page, browser }) => {
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  const number = await placeUnpaid(await context.newPage());
  await context.close();

  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  const opener = page
    .getByRole('region', { name: 'Waiting for payment' })
    .getByRole('button', { name: `Details of order ${number}`, exact: true });
  await opener.click();
  const details = page.getByRole('dialog', { name: `Order ${number}`, exact: true });
  await details.getByRole('button', { name: 'Cancel order' }).click();
  await page
    .getByRole('dialog', { name: `Cancel order ${number}?` })
    .getByRole('button', { name: 'Cancel order' })
    .click();

  await expect(
    details.getByText(`Order ${number} is cancelled. Nothing was charged.`),
  ).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(opener).toBeHidden();
  expect(errors).toEqual([]);
});
