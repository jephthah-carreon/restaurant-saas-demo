import { expect, test, type Page } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

async function openTaxes(page: Page, persona: 'owner' | 'manager') {
  await signInAsPersona(page, 'harbor-grill', persona);
  await page.getByRole('link', { name: 'Taxes' }).click();
  await expect(page.getByRole('heading', { level: 1, name: /^Taxes at / })).toBeVisible();
}

test('the Owner schedules a new tax rate and cancels it', async ({ page }) => {
  // Both projects would change the same store's taxes, and the second save would be refused as stale.
  test.skip(
    test.info().project.name === 'mobile-360',
    'One project edits the store; the page fits a phone below.',
  );
  const errors = trackConsoleErrors(page);
  await openTaxes(page, 'owner');
  await page.getByRole('button', { name: 'Harbor Grill Austin' }).click();
  const tax = page.getByRole('listitem', { name: 'Texas sales tax' });
  await expect(tax.getByText('8.25%')).toBeVisible();
  // Every visitor sees this restaurant, so what is typed on its receipts is fixed.
  await expect(page.getByRole('region', { name: 'Receipts' })).toContainText('Other visitors');
  const cancel = tax.getByRole('button', { name: /^Cancel Texas sales tax change from / });

  try {
    await page.getByRole('button', { name: 'Change Texas sales tax' }).click();
    const dialog = page.getByRole('dialog', { name: 'Texas sales tax at Harbor Grill Austin' });
    const startsOn = dialog.getByLabel('Starts on');
    const nextYear = Number((await startsOn.inputValue()).slice(0, 4)) + 1;
    await dialog.getByLabel('Rate (%)').fill('8.5');
    await startsOn.fill(`${nextYear}-07-01`);
    await dialog.getByRole('button', { name: 'Save' }).click();

    await expect(page.getByText('Texas sales tax saved.')).toBeFocused();
    await page.reload();
    await expect(tax.getByText('8.5%')).toBeVisible();
    await expect(tax.getByText('8.25%')).toBeVisible();
    await expect(page.getByText('Demo rates, not tax advice.')).toBeVisible();
  } finally {
    await page.reload();
    await expect(tax).toBeVisible();
    if (await cancel.isVisible()) {
      await cancel.click();
      await expect(page.getByText('Texas sales tax change cancelled.')).toBeFocused();
      await expect(tax.getByText('8.5%')).toHaveCount(0);
    }
  }

  expect(errors).toEqual([]);
});

test('a Manager sees the taxes, and the page fits the screen', async ({ page }) => {
  await openTaxes(page, 'manager');

  await expect(page.getByRole('listitem', { name: 'Illinois sales tax' })).toBeVisible();
  await expect(page.getByText(/Your role can.t change taxes/)).toBeVisible();
  await expect(page.getByRole('button', { name: /^Change / })).toHaveCount(0);
  await expect(page.getByRole('region', { name: 'Receipts' })).toContainText('Receipt');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );
});
