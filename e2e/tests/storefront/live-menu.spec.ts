import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona } from '../../support/personas';

test('a dish that sells out is marked on the open menu and in the open cart within seconds', async ({
  page,
  browser,
}) => {
  // Two people take their turns here.
  test.slow();
  const errors = trackConsoleErrors(page);
  // Each project works on its own dish, since they share one database and run side by side. No other
  // spec reads or edits these two at this store.
  const dish = test.info().project.name === 'mobile-360' ? 'Key lime pie' : 'Clam chowder';
  await page.goto(`${tenantUrl('harbor-grill')}/chicago`);
  const listed = page.getByRole('listitem').filter({ hasText: dish }).first();
  await listed.getByRole('link', { name: dish, exact: true }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await expect(page.getByRole('link', { name: 'View cart, 1 item' })).toBeVisible();

  const staff = await browser.newContext();
  const backoffice = await staff.newPage();
  await signInAsPersona(backoffice, 'harbor-grill', 'manager', '/manage/menu/store');
  const row = backoffice
    .getByRole('region', { name: 'Items' })
    .getByRole('listitem')
    .filter({ has: backoffice.getByRole('heading', { name: dish, exact: true }) });
  const back = row.getByRole('button', { name: `Put ${dish} back in stock` });

  try {
    await row.getByRole('button', { name: `Mark ${dish} sold out` }).click();
    await backoffice.getByRole('dialog').getByRole('button', { name: 'Mark sold out' }).click();
    await expect(back).toBeVisible();

    // Well before the menu is read again by the clock, once a minute.
    await expect(listed.getByText('Sold out')).toBeVisible({ timeout: 10_000 });

    await page.getByRole('link', { name: 'View cart, 1 item' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.getByText(/sold out/i).first()).toBeVisible();
    await back.click();
    await expect(page.getByText(/sold out/i)).toHaveCount(0, { timeout: 10_000 });
  } finally {
    // The next run needs the dish in stock.
    await backoffice.reload();
    await expect(row).toBeVisible();
    if (await back.isVisible()) {
      await back.click();
      await expect(back).toHaveCount(0);
    }

    await staff.close();
  }

  expect(errors).toEqual([]);
});
