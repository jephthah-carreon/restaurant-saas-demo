import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin reads the platform audit log but has no chain check', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Audit log' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Audit log' })).toBeVisible();
  await expect(page.getByRole('form', { name: 'Filter the audit log' })).toBeVisible();
  await expect(page.getByText(/Loading the audit log/)).toHaveCount(0);
  await expect(page.getByText(/didn.t load/)).toHaveCount(0);
  // Signing in as a demo admin records an entry this admin may see.
  await expect(
    page.getByRole('list', { name: 'Audit entries' }).getByRole('listitem').first(),
  ).toBeVisible();
  await expect(page.getByRole('button', { name: 'Verify every chain now' })).toHaveCount(0);
  expect(errors).toEqual([]);
});
