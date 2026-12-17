import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin opens a shared demo restaurant, which can be renamed but not suspended or deleted', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Harbor Grill' })).toBeVisible();
  await expect(page.getByText('harbor-grill.demo.localhost')).toBeVisible();
  await expect(page.getByText(/one of the demo’s shared restaurants/)).toBeVisible();
  await expect(page.getByLabel('Name')).toHaveValue('Harbor Grill');
  await expect(page.getByLabel('Market')).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Suspend tenant' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Delete tenant' })).toHaveCount(0);
  expect(errors).toEqual([]);
});
