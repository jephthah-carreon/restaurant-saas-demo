import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('a Chicago manager switches delivery off and on again', async ({ page }) => {
  // Both projects would save the same store's settings, and the second save would be refused as stale.
  test.skip(
    test.info().project.name === 'mobile-360',
    'One project edits the store; the settings fit a phone below.',
  );
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Ordering', exact: true }).click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Ordering at Harbor Grill Chicago' }),
  ).toBeVisible();
  const delivery = page.getByLabel('Delivery');
  const save = page.getByRole('button', { name: 'Save ordering settings' });

  try {
    await expect(delivery).toBeChecked();
    await delivery.uncheck();
    await save.click();
    await expect(page.getByText('Ordering settings saved.')).toBeFocused();
    await page.reload();
    await expect(delivery).not.toBeChecked();
  } finally {
    await page.reload();
    await expect(save).toBeVisible();
    if (!(await delivery.isChecked())) {
      await delivery.check();
      await save.click();
      await expect(page.getByText('Ordering settings saved.')).toBeFocused();
    }
  }

  expect(errors).toEqual([]);
});

test('the ordering settings fit the screen', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Ordering', exact: true }).click();
  await expect(page.getByLabel('Orders per slot')).toBeVisible();

  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );
});
