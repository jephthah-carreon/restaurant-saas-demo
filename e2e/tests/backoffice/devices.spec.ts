import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('the demo Manager sees the shared restaurant’s devices, read-only', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'manager');

  await page.getByRole('link', { name: 'Devices' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Devices' })).toBeVisible();
  await expect(page.getByText(/POS and kiosk apps aren.t part of this demo/)).toBeVisible();
  await expect(
    page.getByText(/shared demo restaurant, so its devices can.t be changed/),
  ).toBeVisible();
  // The seed gives each of Harbor Grill's stores an active POS and kiosk.
  const devices = page.getByRole('list', { name: 'Devices' });
  await expect(devices.getByText('Front counter').first()).toBeVisible();
  await expect(devices.getByText('Lobby kiosk').first()).toBeVisible();
  await expect(page.getByRole('button', { name: /^(Settings for|Pair|Disable) / })).toHaveCount(0);
  await expect(page.getByLabel('Device name')).toHaveCount(0);
  expect(errors).toEqual([]);
});
