import { expect, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { makeRestaurant } from '../../support/own-restaurant';
import { signInAsPersona } from '../../support/personas';

test('an owner has customers’ details emptied after a while, and is told what goes first', async ({
  page,
}, testInfo) => {
  test.skip(testInfo.project.name !== 'desktop', 'One a run, in a restaurant of its own.');
  test.setTimeout(90_000);
  const restaurant = await makeRestaurant(page, 'Forgetful Bistro');
  const backOffice = await restaurant.open('back office');
  const errors = trackConsoleErrors(backOffice);
  const menu = backOffice.getByRole('navigation', { name: 'Back office' });
  const keep = backOffice.getByRole('radio', { name: 'Keep them' });
  const days = backOffice.getByLabel('Days to keep them');
  await menu.getByRole('link', { name: 'Customer details' }).click();
  await expect(keep).toBeChecked();

  await backOffice.getByRole('radio', { name: 'Empty them after a while' }).check();
  await days.fill('90');
  await backOffice.getByRole('button', { name: 'Save' }).click();
  const question = backOffice.getByRole('dialog', { name: 'Empty details after 90 days?' });
  await expect(question.getByText(/nothing goes now/)).toBeVisible();
  await expect(question.getByRole('button', { name: 'Cancel' })).toBeFocused();
  await question.getByRole('button', { name: 'Save' }).click();
  await expect(backOffice.getByText('Saved.')).toBeFocused();

  await backOffice.reload();
  await expect(days).toHaveValue('90');
  await keep.check();
  await backOffice.getByRole('button', { name: 'Save' }).click();
  await expect(backOffice.getByText('Saved.')).toBeFocused();
  await expect(question).toBeHidden();

  expect(errors).toEqual([]);
  await backOffice.close();
  await restaurant.giveBack();
});

test('a restaurant that visitors share shows the setting and why it can’t be changed', async ({
  page,
}) => {
  const errors = trackConsoleErrors(page);
  await signInAsPersona(page, 'harbor-grill', 'owner', '/manage/settings/customer-details');

  await expect(page.getByText(/visitors share/)).toBeVisible();
  await expect(page.getByRole('radio', { name: 'Keep them' })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Save' })).toBeHidden();
  expect(errors).toEqual([]);
});
