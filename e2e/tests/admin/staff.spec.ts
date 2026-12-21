import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin sees only themselves among the platform staff', async ({ page }) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Platform staff' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Platform staff' })).toBeVisible();
  const people = page.getByRole('main').getByRole('listitem');
  await expect(people).toHaveCount(1);
  await expect(people).toContainText(/Demo admin #\d{4} \(you\)/);
  await expect(page.getByRole('main').getByRole('button')).toHaveCount(0);
  expect(errors).toEqual([]);
});
