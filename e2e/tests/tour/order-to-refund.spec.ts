import { expect, test, type Locator } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { orderAndPay, pressOnBoard } from '../../support/ordering';
import { signInAsPersona, type SeededTenant } from '../../support/personas';

/** A store in each market: what its receipt says about tax, and what giving the first dish back comes to. */
const stores = [
  {
    city: 'Chicago',
    tenant: 'harbor-grill',
    slug: 'chicago',
    item: 'Walnut brownie',
    extra: 'Canned cola',
    persona: 'manager',
    receipt: 'Receipt',
    // The dishes are priced before tax, and a soft drink has a tax of its own.
    amounts: {
      'Illinois sales tax': '$1.13',
      'Chicago restaurant tax': '$0.05',
      'MPEA food and beverage tax': '$0.11',
      'Chicago soft drink tax': '$0.08',
      Total: '$12.12',
    },
    refund: { amount: '$8.96', tax: '$0.96' },
  },
  {
    city: 'Sydney',
    tenant: 'sunrise',
    slug: 'sydney',
    item: 'Edamame',
    extra: 'Canned lemonade',
    persona: 'owner',
    receipt: 'Tax invoice',
    // The GST is in the prices, and fixtures/open-store.sql gives Sydney a surcharge today.
    amounts: { 'Holiday surcharge (10%)': '$1.15', 'Includes GST': '$1.15', Total: '$12.65' },
    refund: { amount: '$7.00', tax: '$0.64' },
  },
] as const satisfies readonly { tenant: SeededTenant; [key: string]: unknown }[];

const value = (list: Locator, label: string) =>
  list.getByText(label, { exact: true }).locator('xpath=following-sibling::dd[1]');

for (const store of stores) {
  test(`an order in ${store.city}: paid, made, followed and partly given back`, async ({
    page,
    browser,
  }) => {
    // Two people take their turns here, from the menu to the refund.
    test.slow();
    const errors = trackConsoleErrors(page);
    const context = await browser.newContext({ viewport: page.viewportSize() });
    const customer = await context.newPage();
    const customerErrors = trackConsoleErrors(customer);
    const follows = (title: string) =>
      expect(customer.getByRole('heading', { level: 1 })).toHaveText(title, { timeout: 8_000 });

    await signInAsPersona(page, store.tenant, store.persona, '/manage/orders');
    await expect(page.getByText('Live', { exact: true })).toBeVisible({ timeout: 20_000 });

    const number = await orderAndPay(customer, store);
    const receipt = customer.getByRole('region', { name: store.receipt });
    for (const [label, amount] of Object.entries(store.amounts)) {
      await expect(value(receipt, label)).toHaveText(amount);
    }

    // It reaches the open board by itself, and each step there reaches the customer's page.
    await expect(
      page
        .getByRole('region', { name: 'New' })
        .getByRole('article', { name: `Order ${number}`, exact: true }),
    ).toBeVisible({ timeout: 8_000 });
    await pressOnBoard(page, `Start order ${number}`);
    await follows(`Order ${number} is being prepared`);
    await pressOnBoard(page, `Mark order ${number} ready`);
    await follows(`Order ${number} is ready`);
    await pressOnBoard(page, `Hand over order ${number}`);
    await follows(`Order ${number} is complete`);

    await page.getByRole('link', { name: 'All orders' }).click();
    // The number starts again every day, and the newest order comes first.
    await page
      .getByRole('button', { name: `Order ${number}`, exact: true })
      .first()
      .click();
    const details = page.getByRole('dialog', { name: `Order ${number}` });
    await details.getByRole('button', { name: 'Give money back' }).click();
    await details.getByRole('radio', { name: 'Some items' }).check();
    await details.getByLabel(store.item).selectOption('1');
    await details.getByLabel('Why').selectOption('Late');
    await details.getByRole('button', { name: 'See what goes back' }).click();
    const back = details.getByRole('region', { name: 'This goes back' });
    await expect(value(back, `1 × ${store.item}`)).toHaveText(store.refund.amount);
    await expect(value(back, 'Tax in it')).toHaveText(store.refund.tax);
    await back.getByRole('button', { name: `Give back ${store.refund.amount}` }).click();
    // The first refund after a start is slow: the server hasn't run any of it before.
    await expect(
      details.getByText(`${store.refund.amount} went back to the customer.`),
    ).toBeVisible({ timeout: 20_000 });

    // The page stops listening once an order is finished, so the refund is there when the link is opened again.
    await customer.reload();
    await expect(customer.getByText(`${store.refund.amount} goes back to you.`)).toBeVisible();
    await follows(`Order ${number} is complete`);
    expect(errors).toEqual([]);
    expect(customerErrors).toEqual([]);
    await context.close();
  });
}
