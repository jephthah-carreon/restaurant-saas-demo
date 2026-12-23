import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

// Dishes whose prices no back-office spec changes.
const menus = [
  {
    tenant: 'harbor-grill',
    store: 'Harbor Grill Chicago',
    dish: 'Walnut brownie',
    price: '$8.00 before tax',
  },
  {
    tenant: 'harbor-grill',
    store: 'Harbor Grill Austin',
    dish: 'Garden burger',
    price: '$13.50 before tax',
  },
  {
    tenant: 'sunrise',
    store: 'Sunrise Noodle Bar Sydney',
    dish: 'Edamame',
    price: '$7.00 including GST',
  },
];

for (const { tenant, store, dish, price } of menus) {
  test(`a customer reads the menu of ${store}`, async ({ page }) => {
    const errors = trackConsoleErrors(page);
    await page.goto(tenantUrl(tenant));
    // A restaurant with one store has already opened its menu.
    if (tenant === 'harbor-grill') {
      await page.getByRole('link', { name: store }).click();
    }

    await expect(page.getByRole('heading', { level: 1, name: store })).toBeVisible();
    await page.getByRole('link', { name: dish }).click();

    await expect(page.getByRole('dialog', { name: dish }).getByRole('status')).toHaveText(price);
    expect(errors).toEqual([]);
  });
}
