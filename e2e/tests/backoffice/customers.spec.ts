import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

test('an owner finds a customer and opens their order', async ({ page, browser }) => {
  // A checkout comes first.
  test.slow();
  const errors = trackConsoleErrors(page);
  const context = await browser.newContext();
  const number = await orderAndPay(await context.newPage());
  await context.close();

  await signInAsPersona(page, 'harbor-grill', 'owner');
  const menu = page.getByRole('navigation', { name: 'Back office' });
  await menu.getByRole('link', { name: 'Customers' }).click();
  // Whoever ordered last is the first; other tests order too, and all of them as one of a few made-up people.
  const table = page.getByRole('table', { name: 'Customers' });
  await expect(table.getByRole('row').nth(1)).toBeVisible();
  await menu.getByRole('link', { name: 'Orders', exact: true }).click();
  await page.getByRole('main').getByRole('button', { name: 'Harbor Grill Austin' }).click();
  await page.getByRole('link', { name: 'All orders' }).click();
  await page
    .getByRole('button', { name: `Order ${number}`, exact: true })
    .first()
    .click();
  const details = page.getByRole('dialog', { name: `Order ${number}` });
  const email = (await details.getByText(/@example\.test$/).textContent()) ?? '';
  await page.keyboard.press('Escape');
  await menu.getByRole('link', { name: 'Customers' }).click();

  const search = page.getByRole('searchbox', { name: 'Name, email address or phone number' });
  await search.fill(email);
  await search.press('Enter');
  await expect(table.getByRole('row')).toHaveCount(2);
  expect(page.url()).not.toContain(encodeURIComponent(email));

  await table.getByRole('link').click();
  await expect(page.getByText(email)).toBeVisible();
  expect(page.url()).toMatch(/\/customers\/[0-9a-f-]{36}$/);
  const order = page.getByRole('button', { name: `Order ${number} at Harbor Grill Austin` });
  await order.first().click();
  await expect(page.getByRole('dialog', { name: `Order ${number}` })).toContainText(email);
  await page.keyboard.press('Escape');
  await expect(order.first()).toBeFocused();

  await page
    .getByRole('navigation', { name: 'Breadcrumb' })
    .getByRole('link', { name: 'Customers' })
    .click();
  await expect(search).toHaveValue(email);
  expect(errors).toEqual([]);
});
