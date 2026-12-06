import { expect, test } from '@playwright/test';
import { landingUrl } from '../../support/hosts';

test('the landing host answers through Caddy', async ({ page }) => {
  await page.goto(landingUrl);

  await expect(page.getByText(/^Landing placeholder on /)).toBeVisible();
});
