import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees a shared restaurant’s plan and features, and can’t change them', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();

  const section = page.getByRole('region', { name: 'Plan and features' });
  await expect(section.getByLabel('Plan', { exact: true })).toHaveValue('standard');
  await expect(section.getByLabel('Plan', { exact: true })).toBeDisabled();
  await expect(section.getByLabel('Delivery')).toBeChecked();
  await expect(section.getByRole('button', { name: 'Save plan' })).toHaveCount(0);
  expect(errors).toEqual([]);
});
