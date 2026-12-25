import { expect, type Page } from '@playwright/test';
import { signInAsDemoAdmin } from './personas';

/** Makes a restaurant nobody else uses, for a test that would get in the way of others. The demo has twenty places, so give it back. */
export async function makeRestaurant(page: Page, name: string) {
  await signInAsDemoAdmin(page);
  const own = page.getByRole('region', { name: 'A restaurant of your own' });
  await own.getByLabel('Name').fill(name);
  await own.getByRole('button', { name: 'Make it' }).click();
  await expect(own.getByText(`${name} is ready.`)).toBeVisible({ timeout: 20_000 });

  return {
    /** Opens one of its sides in a new tab. */
    open: async (side: 'storefront' | 'back office') => {
      const opened = page.context().waitForEvent('page');
      await own.getByRole('button', { name: `Open the ${side}` }).click();
      const tab = await opened;
      await tab.waitForURL(side === 'storefront' ? '**/main' : '**/manage/**');
      return tab;
    },
    /** A job clears it away within a minute. */
    giveBack: async () => {
      await page
        .getByRole('table', { name: 'Tenants' })
        .getByRole('link', { name, exact: true })
        .click();
      await page.getByRole('button', { name: 'Delete tenant' }).click();
      await page.getByRole('dialog').getByRole('button', { name: 'Delete tenant' }).click();
      await expect(page.getByRole('table', { name: 'Tenants' })).toBeVisible();
    },
  };
}
