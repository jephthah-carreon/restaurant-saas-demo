import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { makeRestaurant } from '../../support/own-restaurant';

test('an owner makes a combo of two dishes and offers one of them as that meal', async ({
  page,
}) => {
  test.setTimeout(90_000);
  const name = `Combo ${test.info().project.name}`;
  const restaurant = await makeRestaurant(page, name);
  try {
    const office = await restaurant.open('back office');
    const errors = trackConsoleErrors(office);
    await office.getByRole('link', { name: 'Menu', exact: true }).click();
    await office.getByRole('link', { name: 'Modifier groups' }).click();

    for (const [group, dish] of [
      ['Lunch main', 'Caesar salad'],
      ['Lunch drink', 'Canned cola'],
    ] as const) {
      await office.getByRole('button', { name: 'Add a modifier group' }).click();
      const form = office.getByRole('dialog', { name: 'Add a modifier group' });
      await form.getByLabel('Name', { exact: true }).fill(group);
      await form.getByLabel('Choose at least').fill('1');
      await form.getByLabel('Choose at most').fill('1');
      const option = form.getByRole('group', { name: 'Option 1' });
      await option.getByLabel('Menu item').selectOption({ label: dish });
      await expect(option.getByLabel('Option name')).toHaveValue(dish);
      await option.getByLabel('Chosen to start with').check();
      await form.getByRole('button', { name: 'Add group' }).click();
      await expect(office.getByText(`${group} added.`)).toBeFocused();
    }

    await office
      .getByRole('navigation', { name: 'Breadcrumb' })
      .getByRole('link', { name: 'Menu' })
      .click();
    await office.getByRole('button', { name: 'Add a combo' }).click();
    const form = office.getByRole('dialog', { name: 'Add a combo' });
    await form.getByLabel('Name', { exact: true }).fill('Lunch combo');
    await form.getByLabel('Price (USD)').fill('13.00');
    await form.getByLabel('Drinks').check();
    for (const group of ['Lunch main', 'Lunch drink']) {
      await form.getByLabel('Add a modifier group').selectOption({ label: group });
      await form.getByRole('button', { name: 'Add to combo' }).click();
    }

    await form.getByRole('button', { name: 'Add combo' }).click();
    await expect(office.getByText('Lunch combo added.')).toBeFocused();
    const row = office
      .getByRole('listitem')
      .filter({ has: office.getByRole('heading', { level: 3, name: 'Lunch combo' }) });
    await expect(row.getByText('Combo', { exact: true })).toBeVisible();

    await office.getByRole('button', { name: 'Edit Caesar salad' }).click();
    const dish = office.getByRole('dialog', { name: 'Edit Caesar salad' });
    await dish.getByLabel('Offer as a meal').selectOption({ label: 'Lunch combo' });
    await dish.getByRole('button', { name: 'Save item' }).click();
    await expect(office.getByText('Caesar salad saved.')).toBeFocused();
    await office.getByRole('button', { name: 'Edit Caesar salad' }).click();
    await expect(
      dish.getByLabel('Offer as a meal').getByRole('option', { selected: true }),
    ).toHaveText('Lunch combo');
    await dish.getByRole('button', { name: 'Cancel' }).click();

    const width = await office.evaluate(() => document.documentElement.scrollWidth);
    expect(width).toBeLessThanOrEqual(office.viewportSize()?.width ?? 0);
    expect(errors).toEqual([]);
  } finally {
    await restaurant.giveBack();
  }
});
