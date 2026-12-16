import { expect, test } from '@playwright/test';
import { tenantUrl } from '../../support/hosts';
import {
  personas,
  type SeededTenant,
  signInAsDemoAdmin,
  signInAsPersona,
  statusFromPage,
} from '../../support/personas';

for (const [tenant, keys] of Object.entries(personas) as [SeededTenant, readonly string[]][]) {
  for (const persona of keys) {
    test(`the handoff signs in the ${tenant} ${persona} persona and lands on the back office`, async ({
      page,
    }) => {
      await signInAsPersona(page, tenant, persona);

      expect(await statusFromPage(page, '/api/auth/sessions')).toBe(200);
    });
  }
}

test('the handoff keeps next on the same host', async ({ page }) => {
  await signInAsPersona(page, 'harbor-grill', 'owner', '/manage/?from=tour');

  expect(new URL(page.url()).search).toBe('?from=tour');
});

test('a key the tenant has no persona for signs nobody in', async ({ page }) => {
  const signIn = page.waitForResponse(/\/api\/auth\/demo\/manager$/);
  await page.goto(`${tenantUrl('sunrise')}/demo/start?persona=manager`);

  expect((await signIn).status()).toBe(404);
  await expect(page.getByRole('status')).toHaveText(
    "This demo sign-in isn't available. Go back and pick another persona.",
  );
});

test('the admin handoff signs in a temporary demo admin with full access', async ({ page }) => {
  await signInAsDemoAdmin(page);

  const session = await page.evaluate(async () => {
    const response = await fetch('/api/platform/auth/session');
    return (await response.json()) as { displayName: string; mfaSetupRequired: boolean };
  });
  expect(session.displayName).toMatch(/^Demo admin #\d{4}$/);
  expect(session.mfaSetupRequired).toBe(false);
  expect(await statusFromPage(page, '/api/platform/tenants')).toBe(200);
});
