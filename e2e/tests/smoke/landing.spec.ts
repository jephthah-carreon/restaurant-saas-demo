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

test('the shared button shows a focus ring, works by keyboard and is styled by the ui theme', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await page.goto(landingUrl);

  const wave = page.getByRole('button', { name: 'Wave back' });
  await expect(wave).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(wave).toBeFocused();
  await expect(wave).toHaveCSS('outline-style', 'solid');
  await expect(wave).toHaveCSS('outline-width', '2px');
  await page.keyboard.press('Enter');

  await expect(page.getByRole('status')).toHaveText('Waved 1 time');
  await expect(wave).toHaveCSS('background-color', /oklch\(0\.21|rgb\(24, 24, 27\)/);
  expect(errors).toEqual([]);
});
