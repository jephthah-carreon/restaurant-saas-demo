import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona, statusFromPage } from '../../support/personas';

test('an analyst compares a report read in three ways', async ({ page }) => {
  // The first queries after a start are slow, and there are twelve steps.
  test.setTimeout(180_000);
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'big-data-bistro', 'analyst');
  await page
    .getByRole('navigation', { name: 'Back office' })
    .getByRole('link', { name: 'Performance' })
    .click();
  await expect(page.getByRole('heading', { name: 'Performance', level: 1 })).toBeVisible();
  await expect(page.getByText(/ orders on SQL Server 20\d\d /)).toBeVisible();

  await page.getByRole('combobox', { name: 'Report' }).selectOption('Taxes');
  await expect(page).toHaveURL(/\/performance\?report=taxes$/);
  await page.getByRole('button', { name: 'Run the comparison' }).press('Enter');

  await expect(
    page.getByText(/^All three ways give the same \d+ rows, to the cent\.$/),
  ).toBeVisible({ timeout: 120_000 });
  const table = page.getByRole('table', { name: 'What each way took' });
  for (const way of ['Orders', 'Orders, with columnstore', 'Summary tables']) {
    await expect(
      table
        .getByRole('row')
        .filter({ has: page.getByRole('rowheader', { name: way, exact: true }) }),
    ).toHaveText(/\d ms/);
  }

  // A wide table scrolls by itself, so the page never does.
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    ),
  ).toBe(true);
  expect(errors).toEqual([]);
});

test('an analyst sees the reports, and nothing else of the restaurant', async ({ page }) => {
  // The first read after a start is slow.
  test.slow();
  await signInAsPersona(page, 'big-data-bistro', 'analyst');

  const nav = page.getByRole('navigation', { name: 'Back office' });
  await expect(nav.getByRole('listitem')).toHaveText([
    'Home',
    'Your account',
    'Reports',
    'Performance',
    'Security',
  ]);
  await nav.getByRole('link', { name: 'Reports' }).click();
  await expect(page.getByRole('heading', { name: 'Reports', level: 1 })).toBeVisible();
  await expect(page.getByText(/^Includes changes up to/)).toBeVisible({ timeout: 45_000 });
  expect(await statusFromPage(page, '/api/backoffice/menu')).toBe(403);
});

test('an owner of another restaurant has no performance page', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'owner');

  const nav = page.getByRole('navigation', { name: 'Back office' });
  await expect(nav.getByRole('link', { name: 'Reports' })).toBeVisible();
  await expect(nav.getByRole('link', { name: 'Performance' })).toHaveCount(0);
  expect(await statusFromPage(page, '/api/backoffice/performance')).toBe(403);
});
