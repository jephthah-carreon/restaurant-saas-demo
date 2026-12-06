import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { expectFaviconLoads } from '../../support/favicon';
import { landingUrl } from '../../support/hosts';

test('the landing host shows the landing hello page', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await page.goto(landingUrl);

  await expect(page.getByRole('heading', { level: 1, name: 'Landing' })).toBeVisible();
  await expect(page.getByText(`Hello from ${new URL(page.url()).host}`)).toBeVisible();
  await expectFaviconLoads(page);
  expect(errors).toEqual([]);
});
