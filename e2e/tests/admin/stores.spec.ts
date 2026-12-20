import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees a shared restaurant’s stores with their tax market, and nothing to change', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();

  const stores = page.getByRole('list', { name: 'Stores' });
  await expect(stores.getByText('/austin, America/Chicago, US tax, active')).toBeVisible();
  await expect(page.getByRole('button', { name: /^(Edit|Deactivate) / })).toHaveCount(0);
  await expect(page.getByLabel('Store name')).toHaveCount(0);
  expect(errors).toEqual([]);
});
