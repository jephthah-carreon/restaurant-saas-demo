import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay, pressOnBoard } from '../../support/ordering';
import { makeRestaurant } from '../../support/own-restaurant';

test('an owner erases a customer once their order is finished, and the order stays', async ({
  page,
}, testInfo) => {
  // One a run, in a restaurant of its own: the shared ones' customers have orders under way in other tests.
  test.skip(testInfo.project.name !== 'desktop');
  test.setTimeout(150_000);
  const restaurant = await makeRestaurant(page, 'Erasing Bistro');
  const guest = await restaurant.open('storefront');
  const number = await orderAndPay(guest, undefined, guest.url());
  await guest.close();

  const backOffice = await restaurant.open('back office');
  const errors = trackConsoleErrors(backOffice);
  const menu = backOffice.getByRole('navigation', { name: 'Back office' });
  const customers = backOffice.getByRole('table', { name: 'Customers' });
  const openCustomer = async () => {
    await menu.getByRole('link', { name: 'Customers' }).click();
    await customers.getByRole('link').click();
  };
  await openCustomer();
  const email = (await backOffice.getByText(/@example\.test$/).textContent()) ?? '';

  await backOffice.getByRole('button', { name: 'Erase details' }).click();
  const dialog = backOffice.getByRole('dialog', { name: /^Erase .+\?$/ });
  await dialog.getByRole('button', { name: 'Erase details' }).click();
  await expect(dialog.getByText(/isn't finished/)).toBeVisible();
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  await expect(backOffice.getByText(email)).toBeVisible();
  // This test asked for the refusal, which is seen both as a response and in the console.
  expect(errors.splice(0)).toEqual([
    expect.stringMatching(/^409 .+\/erase$/),
    expect.stringContaining('409'),
  ]);

  await menu.getByRole('link', { name: 'Orders', exact: true }).click();
  await pressOnBoard(backOffice, `Start order ${number}`);
  await pressOnBoard(backOffice, `Mark order ${number} ready`);
  await pressOnBoard(backOffice, `Hand over order ${number}`);
  await expect(backOffice.getByText(`Order ${number} is completed.`)).toBeVisible();

  await openCustomer();
  await backOffice.getByRole('button', { name: 'Erase details' }).click();
  await dialog.getByRole('button', { name: 'Erase details' }).click();
  await expect(
    backOffice.getByRole('heading', { name: 'Erased customer', exact: true }),
  ).toBeVisible();
  await expect(backOffice.getByText('The details are erased.')).toBeFocused();
  await expect(backOffice.getByText(email)).toBeHidden();

  await backOffice.getByRole('button', { name: new RegExp(`^Order ${number} at`) }).click();
  const order = backOffice.getByRole('dialog', { name: `Order ${number}` });
  await expect(order.getByText('The customer’s details were erased.')).toBeVisible();
  await expect(order.getByText('1 × Walnut brownie')).toBeVisible();
  await backOffice.keyboard.press('Escape');

  await menu.getByRole('link', { name: 'Customers' }).click();
  await expect(customers.getByRole('link', { name: 'Erased customer' })).toBeVisible();
  await menu.getByRole('link', { name: 'Orders', exact: true }).click();
  await backOffice.getByRole('link', { name: 'All orders' }).click();
  await expect(backOffice.getByRole('cell', { name: 'Erased customer' })).toBeVisible();

  expect(errors).toEqual([]);
  await backOffice.close();
  await restaurant.giveBack();
});
