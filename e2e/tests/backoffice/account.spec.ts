import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { signInAsPersona } from '../../support/personas';

test('a demo persona reads its MFA, session and security settings but changes nothing', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner', '/manage/account');

  await expect(page.getByText("their second step can't be changed")).toBeVisible();
  await expect(page.getByText(/\(this session\)/)).toHaveCount(1);
  await expect(page.getByRole('button', { name: 'Sign out everywhere else' })).toHaveCount(0);

  await page.getByRole('link', { name: 'Security' }).click();
  await expect(
    page.getByRole('checkbox', { name: /Require a second sign-in step/ }),
  ).toBeDisabled();
  await expect(
    page.getByText(/^This is a demo restaurant, so its security settings/),
  ).toBeVisible();
  expect(errors).toEqual([]);
});
