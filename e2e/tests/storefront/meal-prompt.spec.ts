import { expect, type Page, test } from '@playwright/test';
import { trackConsoleErrors } from '../../support/console';
import { tenantUrl } from '../../support/hosts';

/** Adds a Harbor burger without pickles by keyboard, and answers the question that follows. */
async function addBurger(page: Page) {
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Harbor burger', exact: true }).first().click();
  const burger = page.getByRole('dialog', { name: 'Harbor burger', exact: true });
  await burger.getByRole('checkbox', { name: 'No pickles' }).focus();
  await page.keyboard.press('Space');
  await burger.getByRole('button', { name: 'Add to cart' }).focus();
  await page.keyboard.press('Enter');
  const question = page.getByRole('dialog', { name: 'Make it a meal?' });
  await expect(question.getByRole('heading', { name: 'Make it a meal?' })).toBeFocused();
  await expect(question).toContainText(
    'Harbor burger is in your cart. You can have it as Harbor burger meal for $1.50 more.',
  );
  expect(await question.evaluate((box) => box.scrollWidth <= box.clientWidth)).toBe(true);
  return question;
}

test('a customer who wants no meal keeps the burger, and is asked once', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const question = await addBurger(page);
  await page.keyboard.press('Tab');
  await expect(question.getByRole('button', { name: 'No thanks' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page.getByRole('link', { name: 'View cart, 1 item' })).toBeVisible();

  await page.getByRole('link', { name: 'Harbor burger', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await page.getByRole('link', { name: 'View cart, 2 items' }).click();
  await expect(page.getByText('Harbor burger meal')).toHaveCount(0);
  await expect(page.getByRole('definition').first()).toHaveText('$29.00');
  expect(errors).toEqual([]);
});

test('a customer makes the burger a meal, with its choices kept', async ({ page }) => {
  const errors = trackConsoleErrors(page);
  const question = await addBurger(page);
  await question.getByRole('button', { name: 'Make it a meal' }).focus();
  await page.keyboard.press('Enter');
  const meal = page.getByRole('dialog', { name: 'Harbor burger meal' });
  await expect(meal.getByRole('heading', { name: 'Harbor burger meal' })).toBeFocused();
  await expect(meal.getByRole('checkbox', { name: 'No pickles' })).toBeChecked();
  await expect(meal.getByRole('status')).toContainText('$16.00');
  await meal.getByRole('button', { name: 'Add to cart' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('dialog')).toHaveCount(0);

  await page.getByRole('link', { name: 'View cart, 1 item' }).click();
  const line = page.getByRole('listitem').filter({ hasText: 'Harbor burger meal' });
  await expect(line.getByText(/^Harbor burger, .*No pickles/)).toBeVisible();
  await expect(page.getByRole('definition').first()).toHaveText('$16.00');
  expect(errors).toEqual([]);
});

test('a double click on Make it a meal leaves the choices of the meal alone', async ({ page }) => {
  const question = await addBurger(page);
  await question.getByRole('button', { name: 'Make it a meal' }).dblclick();
  const meal = page.getByRole('dialog', { name: 'Harbor burger meal' });
  await expect(meal.getByRole('checkbox', { name: 'No pickles' })).toBeChecked();
  await expect(meal.getByRole('status')).toContainText('$16.00');
});

test('a double click on Add to cart leaves the question open', async ({ page }) => {
  await page.goto(`${tenantUrl('harbor-grill')}/austin`);
  await page.getByRole('link', { name: 'Harbor burger', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Add to cart' }).dblclick();
  const question = page.getByRole('dialog', { name: 'Make it a meal?' });
  await expect(question).toBeVisible();
  await page.mouse.click(5, 5);
  await expect(question).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(question).toHaveCount(0);
  await expect(page.getByRole('link', { name: 'View cart, 1 item' })).toBeVisible();
});
