import { expect, type Page } from '@playwright/test';
import { adminUrl, tenantUrl } from './hosts';

/** The demo personas the seed gives each tenant (apps/api/src/Demo.Seed, D2.1). */
export const personas = {
  'harbor-grill': ['owner', 'manager', 'reports', 'auditor'],
  sunrise: ['owner'],
  // From the Compose profile "performance" (db/README.md).
  'big-data-bistro': ['analyst'],
} as const;

export type SeededTenant = keyof typeof personas;

const seedHint =
  'Start the stack as docs/agent-checks.md says: its seed services add the demo tenants and personas';

/** Signs the page in as a demo persona through the handoff a landing-page button uses (D7.2 (2)), then waits for `next`. */
export async function signInAsPersona(
  page: Page,
  tenant: SeededTenant,
  persona: string,
  next = '/manage/',
): Promise<void> {
  const origin = tenantUrl(tenant);
  const signIn = page.waitForResponse(`${origin}/api/auth/demo/${persona}`);
  await page.goto(`${origin}/demo/start?${new URLSearchParams({ persona, next }).toString()}`);
  expect((await signIn).status(), seedHint).toBe(200);
  await page.waitForURL(`${origin}${next}`);
}

/** Signs the page in as a temporary demo platform admin on the admin host (D1.2m), then waits for `next`. */
export async function signInAsDemoAdmin(page: Page, next = '/'): Promise<void> {
  const signIn = page.waitForResponse(`${adminUrl}/api/platform/auth/demo`);
  await page.goto(`${adminUrl}/demo/start?${new URLSearchParams({ next }).toString()}`);
  expect((await signIn).status()).toBe(200);
  await page.waitForURL(`${adminUrl}${next}`);
}

/** The status a same-origin GET from the page gets. */
export function statusFromPage(page: Page, path: string): Promise<number> {
  return page.evaluate(async (url) => (await fetch(url)).status, path);
}
