import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('an owner adds a promo code, changes it and archives it', async ({ page }, { project }) => {
  const errors = trackConsoleErrors(page);
  const code = `T-${project.name.replace(/[^a-z]/gi, '').toUpperCase()}-${Date.now().toString(36).toUpperCase()}`;
  await signInAsPersona(page, 'harbor-grill', 'owner');
  await page.getByRole('link', { name: 'Promo codes' }).click();

  // The code the demo comes with is for every visitor.
  const own = page.getByRole('listitem', { name: 'WELCOME10' });
  await expect(own.getByText('10% off')).toBeVisible();
  await expect(own.getByRole('button')).toHaveCount(0);

  await page.getByRole('button', { name: 'Add a promo code' }).click();
  await page.getByLabel('Code', { exact: true }).fill(code.toLowerCase());
  await page.getByRole('radio', { name: 'An amount' }).check();
  await page.getByLabel('Amount off (USD)').fill('5');
  await page.getByLabel('Minimum order (USD, optional)').fill('30');
  await page.getByLabel('Last day (optional)').fill('2099-12-31');
  await page.getByRole('button', { name: 'Add code' }).click();
  await expect(page.getByText(`${code} added.`)).toBeFocused();
  const row = page.getByRole('listitem', { name: code });
  await expect(row.getByText('$5.00 off orders of $30.00 or more')).toBeVisible();
  await expect(row.getByText('Until Dec 31, 2099')).toBeVisible();

  await page.getByRole('button', { name: `Edit ${code}` }).click();
  await page.getByLabel('How many orders can use it (optional)').fill('5');
  await page.getByRole('button', { name: 'Save code' }).click();
  await expect(row.getByText('Used 0 of 5 times')).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );

  await page.getByRole('button', { name: `Archive ${code}` }).click();
  await page.getByRole('button', { name: 'Archive code' }).click();
  await expect(page.getByText(`${code} archived.`)).toBeFocused();
  await expect(row).toHaveCount(0);
  expect(errors).toEqual([]);
});

test('a manager of one store sees the codes and changes none', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Promo codes' }).click();

  await expect(page.getByRole('listitem', { name: 'WELCOME10' })).toBeVisible();
  await expect(page.getByText(/needs access to every store/)).toBeVisible();
  await expect(page.getByRole('button', { name: /^(Add|Edit|Archive)/ })).toHaveCount(0);
});
