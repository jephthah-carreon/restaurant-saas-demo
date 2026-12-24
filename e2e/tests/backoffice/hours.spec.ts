import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('a Chicago manager adds hours to a day and takes them away again', async ({ page }) => {
  // Both projects would save the same store's week, and the second save would be refused as stale.
  test.skip(
    test.info().project.name === 'mobile-360',
    'One project edits the store; hours fit a phone below.',
  );
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Opening hours' }).click();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Opening hours at Harbor Grill Chicago' }),
  ).toBeVisible();
  await expect(page.getByText('Applies from tomorrow’s trading day')).toBeVisible();
  const save = page.getByRole('button', { name: 'Save opening hours' });
  const added = page.getByRole('group', { name: 'Monday, hours 2' });

  // fixtures/open-store.sql has this store open all week, except for the last ten minutes of Monday.
  try {
    await page.getByRole('button', { name: 'Add hours on Monday' }).click();
    await added.getByLabel('Opens').fill('21:00');
    await added.getByLabel('Closes').fill('23:58');
    await save.click();
    await expect(added.getByText('The store is already open then.')).toBeVisible();

    await added.getByLabel('Opens').fill('23:55');
    await save.click();
    await expect(page.getByText('Opening hours saved.')).toBeFocused();
    await page.reload();
    await expect(added.getByLabel('Closes')).toHaveValue('23:58');
  } finally {
    await page.reload();
    await expect(save).toBeVisible();
    const remove = page.getByRole('button', { name: 'Remove hours: Monday, hours 2' });
    if (await remove.isVisible()) {
      await remove.click();
      await save.click();
      await expect(page.getByText('Opening hours saved.')).toBeFocused();
    }
  }

  // The refused overlap is the one failed request.
  expect(errors.filter((error) => error.startsWith('400 '))).toHaveLength(1);
  expect(errors.filter((error) => !error.includes('400'))).toEqual([]);
});

test('the week fits the screen', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'manager');
  await page.getByRole('link', { name: 'Opening hours' }).click();
  await expect(page.getByRole('group', { name: 'Friday' }).first()).toBeVisible();

  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(
    true,
  );
});
