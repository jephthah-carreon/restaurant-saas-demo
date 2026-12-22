import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('the demo owner changes what a modifier option costs and puts it back', async ({
  page,
}, testInfo) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner', '/manage/menu');

  await page.getByRole('link', { name: 'Modifier groups' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Modifier groups' })).toBeVisible();
  await expect(page.getByText(/names and options stay as they are/)).toBeVisible();

  // The desktop and phone runs share the restaurant, so each changes its own group. The option is the group's third.
  const { group, option } =
    testInfo.project.name === 'desktop'
      ? { group: 'Choose a side', option: 'Onion rings' }
      : { group: 'Add extras', option: 'Avocado' };
  const row = page
    .getByRole('listitem')
    .filter({ has: page.getByRole('heading', { level: 2, name: group }) });

  /** Saves the price `next` answers for the one shown, and answers the one it replaced. */
  async function changePrice(next: (shown: string) => string) {
    await row.getByRole('button', { name: `Edit ${group}` }).click();
    const dialog = page.getByRole('dialog', { name: `Edit ${group}` });
    const fields = dialog.getByRole('group', { name: 'Option 3' });
    await expect(fields.getByLabel('Option name')).toHaveValue(option);
    await expect(fields.getByLabel('Option name')).not.toBeEditable();
    const price = fields.getByLabel('Adds to the price (USD)');
    const before = await price.inputValue();
    await price.fill(next(before));
    await dialog.getByRole('button', { name: 'Save group' }).click();
    await expect(page.getByText(`${group} saved.`)).toBeFocused();
    await expect(row.getByText(`${option} (+$${next(before)})`)).toBeVisible();
    return before;
  }

  const before = await changePrice((shown) => (shown === '3.25' ? '3.75' : '3.25'));
  try {
    await page.reload();
    await expect(row.getByText(new RegExp(`${option} \\(\\+\\$3\\.[27]5\\)`))).toBeVisible();
  } finally {
    await changePrice(() => before);
  }

  expect(errors).toEqual([]);

  // A refusal shows where the reader is, not only at the top of a long form.
  await page.route('**/api/backoffice/menu/modifier-groups/*', (route) =>
    route.fulfill({ status: 409, contentType: 'application/problem+json', body: '{"status":409}' }),
  );
  await row.getByRole('button', { name: `Edit ${group}` }).click();
  const dialog = page.getByRole('dialog', { name: `Edit ${group}` });
  await dialog.getByRole('button', { name: 'Save group' }).click();
  await expect(dialog.getByRole('alert')).toBeInViewport({ ratio: 1 });

  const width = await page.evaluate(() => document.documentElement.scrollWidth);
  expect(width).toBeLessThanOrEqual(page.viewportSize()?.width ?? 0);
});
