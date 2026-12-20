import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees how the platform is doing', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Health' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Health' })).toBeVisible();
  await expect(page.getByRole('region', { name: 'Database migrations' })).toContainText(
    /\d{14}_\w+/,
  );
  await expect(page.getByRole('row', { name: /^Every request/ })).toBeVisible();
  await expect(page.getByRole('region', { name: 'Backups' })).toContainText('Not set up yet.');
  expect(errors).toEqual([]);
});
