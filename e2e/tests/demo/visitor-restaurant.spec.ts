import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsDemoAdmin, statusFromPage } from '../../support/personas';

test('a visitor makes a restaurant, orders in it and runs it, and nobody else can open it', async ({
  page,
  browser,
}, testInfo) => {
  // One a run: the demo has twenty places.
  test.skip(testInfo.project.name !== 'desktop');
  // Three tabs, a checkout, and up to a minute until the job clears the restaurant away.
  test.setTimeout(180_000);
  const errors = trackConsoleErrors(page);
  const name = 'Corner Bistro';

  await signInAsDemoAdmin(page);
  const own = page.getByRole('region', { name: 'A restaurant of your own' });
  await own.getByLabel('Name').fill(name);
  await own.getByRole('button', { name: 'Make it' }).click();
  await expect(own.getByText(`${name} is ready.`)).toBeVisible({ timeout: 20_000 });
  await expect(page.getByRole('table', { name: 'Tenants' }).getByText(name)).toBeVisible();

  const tabErrors: string[][] = [];
  page.context().on('page', (tab) => tabErrors.push(trackConsoleErrors(tab)));
  const opened = page.context().waitForEvent('page');
  await own.getByRole('button', { name: 'Open the storefront' }).click();
  const guest = await opened;
  // Its one store, which the list of stores leads straight to.
  await guest.waitForURL('**/main');
  const origin = new URL(guest.url()).origin;
  expect(origin).toMatch(/^https:\/\/demo-\d\d\./);

  await guest.getByRole('link', { name: 'Walnut brownie', exact: true }).first().click();
  await guest.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await guest.getByRole('link', { name: 'View cart, 1 item' }).click();
  await guest.getByRole('link', { name: 'Go to checkout' }).click();
  await guest.getByRole('radio', { name: /approved/ }).check();
  await guest.getByRole('button', { name: /^Pay \$/ }).click();
  await expect(guest.getByRole('heading', { level: 1, name: /^Order \d+ is placed$/ })).toBeVisible(
    { timeout: 20_000 },
  );

  const second = page.context().waitForEvent('page');
  await own.getByRole('button', { name: 'Open the back office' }).click();
  const backOffice = await second;
  await backOffice.waitForURL(`${origin}/manage/**`);
  await expect(backOffice.getByText(name).first()).toBeVisible({ timeout: 20_000 });

  const stranger = await browser.newContext();
  try {
    const other = await stranger.newPage();
    await other.goto(origin);
    await expect(
      other.getByRole('heading', { name: "There's no restaurant at this address" }),
    ).toBeVisible();
    expect(await statusFromPage(other, '/api/storefront/stores')).toBe(404);
    expect(await statusFromPage(other, '/api/auth/csrf-token')).toBe(404);
    await other.goto(`${origin}/visit#code=made-up`);
    await expect(
      other.getByRole('heading', { name: 'This link doesn’t work any more' }),
    ).toBeVisible();
  } finally {
    await stranger.close();
  }

  expect(tabErrors.flat()).toEqual([]);
  await guest.close();
  await backOffice.close();

  // Gives the place back: the job clears it away within a minute.
  await page.getByRole('table', { name: 'Tenants' }).getByRole('link', { name }).click();
  await page.getByRole('button', { name: 'Delete tenant' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Delete tenant' }).click();
  await expect(page.getByRole('table', { name: 'Tenants' })).toBeVisible();
  await expect(async () => {
    await page.reload();
    await expect(own.getByRole('button', { name: 'Make it' })).toBeEnabled({ timeout: 5_000 });
  }).toPass({ timeout: 90_000 });

  expect(errors).toEqual([]);
});

test('an ordinary restaurant has no private link to open', async ({ page }) => {
  await page.goto(`${tenantUrl('harbor-grill')}/visit#code=made-up`);

  await expect(
    page.getByRole('heading', { name: 'This link doesn’t work any more' }),
  ).toBeVisible();
});
