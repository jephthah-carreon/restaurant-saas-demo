import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsDemoAdmin } from '../../support/personas';

test('a demo admin finds a demo account by email and sees its restaurant, with nothing to change', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);

  await signInAsDemoAdmin(page);
  await page.getByRole('link', { name: 'Users' }).click();
  await page.getByLabel('Email').fill('owner@harbor-grill.example.test');
  await page.getByRole('button', { name: 'Find' }).click();

  await expect(
    page.getByRole('heading', { name: 'owner@harbor-grill.example.test' }),
  ).toBeVisible();
  await expect(page.getByText(/shared demo account/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Lock account' })).toHaveCount(0);

  await page.getByRole('link', { name: 'Harbor Grill' }).click();
  const members = page.getByRole('list', { name: 'Members' });
  await expect(
    members.getByText('owner@harbor-grill.example.test', { exact: false }),
  ).toBeVisible();
  await expect(page.getByRole('button', { name: 'Remove Owner' })).toHaveCount(0);
  await expect(page.getByLabel("Owner's email")).toHaveCount(0);
  expect(errors).toEqual([]);
});
