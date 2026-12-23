import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test("a store's table codes show, fit the screen and print without the rest of the page", async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Tables' }).click();
  await page.getByRole('button', { name: 'Harbor Grill Austin' }).click();

  const table = page.getByRole('listitem', { name: 'Table 1', exact: true });
  await expect(table.getByRole('img', { name: 'QR code for table 1' })).toBeVisible();
  // Every visitor's tour scans these codes, so nobody changes them.
  await expect(page.getByText(/shared demo restaurant/)).toBeVisible();
  await expect(page.getByRole('button', { name: /^(Rename|Replace|Archive|Add)/ })).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );

  await page.emulateMedia({ media: 'print' });
  await expect(table.getByRole('img')).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'Back office' })).toBeHidden();
  await expect(table.getByRole('button')).toHaveCount(0);
  expect(errors).toEqual([]);
});
