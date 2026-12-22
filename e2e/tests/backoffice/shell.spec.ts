import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';
import { signInAsPersona } from '../../support/personas';

test('a demo persona lands signed in, switches persona and signs out', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const origin = tenantUrl('harbor-grill');
  await signInAsPersona(page, 'harbor-grill', 'owner');

  await expect(page.getByText('You are signed in as Owner at Harbor Grill.')).toBeVisible();
  const store = page.getByRole('combobox', { name: 'Store' });
  await store.selectOption({ label: 'Harbor Grill Chicago' });
  await page.reload();
  await expect(store.locator('option:checked')).toHaveText('Harbor Grill Chicago');

  await page.getByRole('link', { name: 'Switch to Manager' }).click();
  await page.waitForURL(`${origin}/manage/`);
  await expect(page.getByText('You are signed in as Manager at Harbor Grill.')).toBeVisible();
  // The Manager works in one store, so there is nothing to switch.
  await expect(page.getByText('Harbor Grill Chicago', { exact: true })).toBeVisible();
  await expect(store).toHaveCount(0);
  expect(errors).toEqual([]);

  await page.getByRole('button', { name: 'Sign out' }).click();
  await page.waitForURL(`${origin}/manage/sign-in?next=%2F`);
  await page.reload();
  await expect(
    page.getByRole('heading', { level: 1, name: 'Sign in to the back office' }),
  ).toBeVisible();
});

test('an address that matches no page keeps the menu', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'auditor', '/manage/nowhere');

  await expect(page.getByRole('heading', { level: 1, name: 'Page not found' })).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'Back office' })).toBeVisible();
});
