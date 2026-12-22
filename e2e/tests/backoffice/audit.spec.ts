import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('the demo Owner reads the audit log and filters it', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner');

  await page.getByRole('link', { name: 'Audit log' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Audit log' })).toBeVisible();
  await expect(page.getByText(/Loading the audit log/)).toHaveCount(0);
  await expect(page.getByText(/didn.t load/)).toHaveCount(0);
  // The seed and the demo sign-in leave entries in Harbor Grill's log.
  await expect(
    page.getByRole('list', { name: 'Audit entries' }).getByRole('listitem').first(),
  ).toBeVisible();
  await page.getByLabel('Action').fill('nothing.matches.');
  await page.getByRole('button', { name: 'Filter' }).click();
  await expect(page.getByText('No entries match.')).toBeVisible();
  expect(errors).toEqual([]);
});

test('a demo persona without audit.read has no audit log', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'manager');

  await expect(page.getByRole('navigation', { name: 'Back office' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Audit log' })).toHaveCount(0);
});
