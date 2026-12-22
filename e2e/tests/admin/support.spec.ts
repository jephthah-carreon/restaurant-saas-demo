import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin starts a support session in a shared restaurant, opens its back office and ends it', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Harbor Grill' }).click();
  await page.getByRole('button', { name: 'Start support session' }).click();
  await page.getByLabel('Reason').fill('Checking the menu');
  await page.getByRole('button', { name: 'Start session' }).click();
  await expect(page.getByText('Support session started in Harbor Grill.')).toBeVisible();

  const tabErrors: string[][] = [];
  page.context().on('page', (tab) => tabErrors.push(trackConsoleErrors(tab)));
  const opened = page.context().waitForEvent('page');
  await page.getByRole('button', { name: 'Open back office' }).click();
  const backOffice = await opened;
  await expect(backOffice.getByText(/^Support: Demo admin #\d+ \(platform staff\)$/)).toBeVisible();
  await expect(backOffice.getByText('Platform Support')).toBeVisible();
  expect(new URL(backOffice.url()).hash).toBe('');
  await backOffice.close();

  await page.getByRole('link', { name: 'Support sessions' }).click();
  const open = page.getByRole('main').getByRole('listitem');
  await expect(open).toHaveCount(1);
  await expect(open).toContainText('Checking the menu');
  await open.getByRole('button', { name: /End session/ }).click();
  await expect(page.getByText('No support sessions are open.')).toBeVisible();
  expect(errors).toEqual([]);
  expect(tabErrors.flat()).toEqual([]);
});
