import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsDemoAdmin, signInAsPersona } from '../../support/personas';

test('technical tour: a support session looks, is allowed to change a price, ends, and the Owner sees it', async ({
  page,
}, testInfo) => {
  // Three sign-ins and four tabs: close to the usual limit on a busy machine.
  test.slow();
  const errors = trackConsoleErrors(page);
  // Short: nine digits or more read as a phone number, and the reason has 40 characters.
  const stamp = `${testInfo.project.name} ${Date.now() % 1e7}`;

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
  await dialog.getByLabel('Reason for changes').fill('Correct a price');
  await dialog.getByRole('button', { name: 'Allow changes' }).click();
  await expect(allowTab.getByText(/Changes allowed in Harbor Grill/)).toBeVisible();
  await allowTab.close();

  await backOffice.reload();
  await expect(backOffice.getByRole('alert')).toContainText('can make changes');
  await backOffice.getByRole('link', { name: 'Menu', exact: true }).click();
  // Each project prices its own dish, so the two can run at once.
  const dish = testInfo.project.name === 'desktop' ? 'Fountain soda' : 'Iced tea';
  const row = backOffice
    .getByRole('listitem')
    .filter({ has: backOffice.getByRole('heading', { level: 3, name: dish }) });
  const changePrice = async (next: (shown: string) => string) => {
    await row.getByRole('button', { name: `Edit ${dish}` }).click();
    const price = backOffice.getByRole('dialog').getByLabel('Price (USD)');
    const before = await price.inputValue();
    await price.fill(next(before));
    await backOffice.getByRole('button', { name: 'Save item' }).click();
    await expect(backOffice.getByText(`${dish} saved.`)).toBeFocused();
    return { before, after: next(before) };
  };
  const { before, after } = await changePrice((shown) => (shown === '4.25' ? '4.75' : '4.25'));

  try {
    const customer = await page.context().newPage();
    await customer.goto(`${tenantUrl('harbor-grill')}/austin`);
    await expect(
      customer.getByRole('listitem').filter({ hasText: dish }).getByText(`$${after}`),
    ).toBeVisible();
    await customer.close();
  } finally {
    await changePrice(() => before);
  }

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
  await expect(notice).toContainText('reason: Correct a price');
  await expect(notice.getByText(/\(MenuItem [0-9a-f-]+\)/).first()).toBeVisible();
  await notice.getByRole('button', { name: /^Dismiss the notice about/ }).click();
  await expect(
    backOffice.getByText(/^Dismissed the notice about Demo admin #\d+\.$/),
  ).toBeVisible();
  expect(errors).toEqual([]);
  expect(tabErrors.flat()).toEqual([]);
});
