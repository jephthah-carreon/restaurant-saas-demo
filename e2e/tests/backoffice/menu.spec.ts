import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('the demo owner changes a price on the shared menu and puts it back', async ({
  page,
}, testInfo) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner');

  await page.getByRole('link', { name: 'Menu' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Menu' })).toBeVisible();
  await expect(page.getByText(/names and descriptions stay as they are/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Add a preset dish' })).toBeVisible();
  await expect(page.getByRole('button', { name: /^(Add an item|Rename )/ })).toHaveCount(0);

  // The desktop and phone runs share the restaurant, so each changes its own item, one that is in a single category.
  const item = testInfo.project.name === 'desktop' ? 'Grilled salmon' : 'Key lime pie';
  const row = page
    .getByRole('listitem')
    .filter({ has: page.getByRole('heading', { level: 3, name: item }) });

  /** Saves the price `next` answers for the one shown, and answers the one it replaced. */
  async function changePrice(next: (shown: string) => string) {
    await row.getByRole('button', { name: `Edit ${item}` }).click();
    const dialog = page.getByRole('dialog', { name: `Edit ${item}` });
    await expect(dialog.getByLabel('Name', { exact: true })).not.toBeEditable();
    const price = dialog.getByLabel('Price (USD)');
    const before = await price.inputValue();
    await price.fill(next(before));
    await dialog.getByRole('button', { name: 'Save item' }).click();
    await expect(page.getByText(`${item} saved.`)).toBeFocused();
    await expect(row.getByText(`$${next(before)}`)).toBeVisible();
    return before;
  }

  const before = await changePrice((shown) => (shown === '41.25' ? '42.25' : '41.25'));
  try {
    await page.reload();
    await expect(row.getByText(/^\$4[12]\.25$/)).toBeVisible();
  } finally {
    await changePrice(() => before);
  }

  const width = await page.evaluate(() => document.documentElement.scrollWidth);
  expect(width).toBeLessThanOrEqual(page.viewportSize()?.width ?? 0);
  expect(errors).toEqual([]);
});
