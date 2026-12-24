import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { sydney } from '../../support/ordering';
import { signInAsPersona } from '../../support/personas';

// fixtures/open-store.sql gives Sydney this surcharge today.
const line = 'Holiday surcharge (10%)';

test('a holiday surcharge is on the menu, in the cart, at checkout and on the receipt', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await page.goto(`${tenantUrl(sydney.tenant)}/${sydney.slug}`);
  await expect(page.getByText('Holiday surcharge: 10% is added to orders today.')).toBeVisible();

  await page.getByRole('link', { name: sydney.item, exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  await expect(page.getByText(line)).toBeVisible();

  await page.getByRole('link', { name: 'Go to checkout' }).click();
  await page.getByRole('radio', { name: /approved/ }).check();
  await expect(page.getByText(line)).toBeVisible();
  await page.getByRole('button', { name: /^Pay \$/ }).click();

  await expect(page.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ })).toBeVisible({
    timeout: 20_000,
  });
  await expect(page.getByText(line)).toBeVisible();
  expect(errors).toEqual([]);
});

test('the back office shows the surcharge of a store', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'sunrise', 'owner');
  await page.getByRole('link', { name: 'Payments' }).click();

  await expect(page.getByLabel('Surcharge name')).toHaveValue('Holiday surcharge');
  await expect(page.getByLabel('Holiday 1')).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Add a holiday' })).toHaveCount(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );
  expect(errors).toEqual([]);
});
