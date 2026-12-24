import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('a Chicago manager prices a dish for the store and marks it sold out', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Menu', exact: true }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Menu' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Add a preset dish' })).toHaveCount(0);
  await page.getByRole('link', { name: 'Store prices and stock' }).click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Menu at Harbor Grill Chicago' }),
  ).toBeVisible();

  // Each project works on its own dish, since they share one database and run side by side. No other
  // spec reads or edits these two.
  const name = test.info().project.name === 'mobile-360' ? 'Smokehouse burger' : 'Fish and chips';
  const row = page
    .getByRole('region', { name: 'Items' })
    .getByRole('listitem')
    .filter({ has: page.getByRole('heading', { name, exact: true }) });
  const dialog = page.getByRole('dialog');
  const price = dialog.getByLabel('Price here (USD)');
  await expect(row.getByText(/^Base price \$/)).toBeVisible();

  try {
    await row.getByRole('button', { name: `Edit ${name}` }).click();
    await price.fill('19.75');
    await dialog.getByRole('button', { name: 'Save' }).click();
    await expect(page.getByText(`${name} saved.`)).toBeFocused();
    await page.reload();
    await expect(row.getByText('$19.75 here')).toBeVisible();
    await expect(row.getByText(/^Base price \$/)).toBeVisible();

    await row.getByRole('button', { name: `Mark ${name} sold out` }).click();
    await dialog.getByLabel('For how long').selectOption({ label: 'For 2 hours' });
    await dialog.getByRole('button', { name: 'Mark sold out' }).click();
    await expect(row.getByText(/^Sold out until .+, marked by Diego Ramirez$/)).toBeVisible();
    await row.getByRole('button', { name: `Put ${name} back in stock` }).click();
    await expect(page.getByText(`${name} is back in stock.`)).toBeFocused();
  } finally {
    // The seed adds no store prices or marks, so the next run needs them gone. They may be there from this one or not.
    await page.reload();
    await expect(row).toBeVisible();
    const back = row.getByRole('button', { name: `Put ${name} back in stock` });
    if (await back.isVisible()) {
      await back.click();
    }

    await row.getByRole('button', { name: `Edit ${name}` }).click();
    await price.clear();
    await dialog.getByRole('button', { name: 'Save' }).click();
    // The open dialog hides the row, so only this says that the save arrived.
    await expect(page.getByText(`${name} saved.`)).toBeFocused();
    await expect(row.getByText('$19.75 here')).toHaveCount(0);
  }

  expect(errors).toEqual([]);
});
