import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees a shared restaurant’s devices and their count, and can’t disable them', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();

  const devices = page.getByRole('list', { name: 'POS terminals and kiosks' });
  await expect(devices.getByText('Front counter').first()).toBeVisible();
  await expect(page.getByText('Devices in use')).toBeVisible();
  await expect(page.getByRole('button', { name: /^Disable / })).toHaveCount(0);
  expect(errors).toEqual([]);
});
