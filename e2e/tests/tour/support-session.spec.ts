import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin, signInAsPersona } from '../../support/personas';

test('technical tour: a support session looks, is allowed to change a device, ends, and the Owner sees it', async ({
  page,
}, testInfo) => {
  const errors = trackConsoleErrors(page);
  const stamp = `${testInfo.project.name} ${Date.now()}`;
  const deviceName = `Front counter ${stamp}`;

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();
  await page.getByRole('button', { name: 'Start support session' }).click();
  await page.getByLabel('Reason').fill(`Tour ${stamp}`);
  await page.getByRole('button', { name: 'Start session' }).click();
  await expect(page.getByText('Support session started in Harbor Grill.')).toBeVisible();

  // Tabs are tracked from their first request, so the handoff and the admin tab count too.
  const tabErrors: string[][] = [];
  page.context().on('page', (tab) => tabErrors.push(trackConsoleErrors(tab)));
  const opened = page.context().waitForEvent('page');
  await page.getByRole('button', { name: 'Open back office' }).click();
  const backOffice = await opened;
  await expect(
    backOffice.getByRole('status').filter({ hasText: 'can look but not change anything' }),
  ).toBeVisible();
  await expect(backOffice.getByText(/\d+ minutes left/)).toBeVisible();

  const admin = backOffice.context().waitForEvent('page');
  await backOffice.getByRole('link', { name: 'Allow changes' }).click();
  const allowTab = await admin;
  const dialog = allowTab.getByRole('dialog', { name: 'Allow changes in Harbor Grill?' });
  await dialog.getByLabel('Reason for changes').fill('Rename a device');
  await dialog.getByRole('button', { name: 'Allow changes' }).click();
  await expect(allowTab.getByText(/Changes allowed in Harbor Grill/)).toBeVisible();
  await allowTab.close();

  await backOffice.reload();
  await expect(backOffice.getByRole('alert')).toContainText('can make changes');
  await backOffice.getByRole('link', { name: 'Devices' }).click();
  // Each project renames a different store's counter, so the two can run at once.
  const settings = backOffice.getByRole('button', { name: /^Settings for Front counter/ });
  await (testInfo.project.name === 'desktop' ? settings.first() : settings.last()).click();
  const deviceDialog = backOffice.getByRole('dialog');
  await deviceDialog.getByLabel('Device name').fill(deviceName);
  await deviceDialog.getByRole('button', { name: 'Save device' }).click();
  await expect(
    backOffice.getByRole('status').filter({ hasText: `${deviceName} saved.` }),
  ).toBeVisible();

  await backOffice.getByRole('button', { name: 'End session' }).click();
  const end = backOffice.getByRole('dialog', { name: 'End your support session in Harbor Grill?' });
  await end.getByRole('button', { name: 'End session' }).click();
  await expect(
    backOffice.getByText(/Ended the support session of Demo admin #\d+ in Harbor Grill/),
  ).toBeVisible();

  await signInAsPersona(backOffice, 'harbor-grill', 'owner');
  await backOffice.getByRole('link', { name: /^Notices/ }).click();
  const notice = backOffice
    .getByRole('list', { name: 'Notices' })
    .getByRole('listitem')
    .filter({ hasText: `Reason: Tour ${stamp}` });
  await expect(notice).toContainText('Changes were allowed.');
  await expect(notice).toContainText('reason: Rename a device');
  await expect(notice.getByText(/\(Device [0-9a-f-]+\)/).first()).toBeVisible();
  await notice.getByRole('button', { name: /^Dismiss the notice about/ }).click();
  await expect(
    backOffice.getByText(/^Dismissed the notice about Demo admin #\d+\.$/),
  ).toBeVisible();
  expect(errors).toEqual([]);
  expect(tabErrors.flat()).toEqual([]);
});
