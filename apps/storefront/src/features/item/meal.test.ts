import { expect, test } from 'vitest';
import type { MenuItem } from '../menu/menu-query';
import { mealChoices, mealOf, mealPrice } from './meal';

const usd = (amount: number) => ({ amount, currency: 'USD' });
const option = (id: string, delta = 0, extra = {}) => ({
  id,
  name: id,
  priceDelta: usd(delta),
  isDefault: false,
  isSoldOut: false,
  part: null,
  ...extra,
});
const group = (id: string, options: unknown[], extra = {}) => ({
  id,
  name: id,
  minSelections: 1,
  maxSelections: 1,
  freeSelections: 0,
  options,
  ...extra,
});
const extras = group('extras', [option('bacon', 250), option('egg', 175)], {
  minSelections: 0,
  maxSelections: null,
});
const side = group('side', [option('fries', 0, { isDefault: true }), option('salad', 150)]);
const partOf = (menuItemId: string, modifierGroups: unknown[] = []) => ({
  part: { menuItemId, dietaryTags: [], modifierGroups },
});
const item = (extra: object) =>
  ({
    id: 'burger',
    name: 'Burger',
    price: usd(1450),
    isSoldOut: false,
    mealComboId: 'meal',
    modifierGroups: [side, extras],
    ...extra,
  }) as unknown as MenuItem;
const burger = item({});
const mains = (extra = {}) =>
  group('mains', [
    option('wrapped', 0, { isDefault: true, ...partOf('wrap') }),
    option('burgered', 100, { ...partOf('burger', [side, extras]), ...extra }),
  ]);
const drinks = group('drinks', [option('cola', 0, { isDefault: true }), option('shake', 300)]);
const meal = (extra = {}) =>
  item({
    id: 'meal',
    price: usd(1600),
    mealComboId: null,
    modifierGroups: [mains(), drinks],
    ...extra,
  });

test.each([
  ['it can be had', meal(), true],
  ['it is sold out', meal({ isSoldOut: true }), false],
  ['the item is sold out in it', meal({ modifierGroups: [mains({ isSoldOut: true })] }), false],
  ['the item is not in it', meal({ modifierGroups: [drinks] }), false],
  ['it is not on the menu', undefined, false],
])('a meal is offered only while it can be had with the item: %s', (_, combo, offered) => {
  expect(mealOf(combo ? [burger, combo] : [burger], burger)?.id).toBe(offered ? 'meal' : undefined);
});

test('the meal has the item with its choices in place of the default, and defaults for the rest', () => {
  expect(mealChoices(meal(), burger, { optionIds: ['salad', 'bacon'] })).toEqual({
    optionIds: ['burgered', 'cola'],
    parts: [{ optionId: 'burgered', optionIds: ['salad', 'bacon'] }],
  });
});

test('a meal of two mains keeps its other default', () => {
  const two = group(
    'mains',
    [
      option('wrapped', 0, { isDefault: true, ...partOf('wrap') }),
      option('souped', 0, { isDefault: true, ...partOf('soup') }),
      option('burgered', 0, partOf('burger')),
    ],
    { minSelections: 2, maxSelections: 2 },
  );

  expect(mealChoices(meal({ modifierGroups: [two] }), burger, { optionIds: [] })).toEqual({
    optionIds: ['wrapped', 'burgered'],
  });
});

test('a default that is sold out leaves its place to one that can be had', () => {
  const two = group(
    'mains',
    [
      option('wrapped', 0, { isDefault: true, isSoldOut: true, ...partOf('wrap') }),
      option('souped', 0, { isDefault: true, ...partOf('soup') }),
      option('burgered', 0, partOf('burger')),
    ],
    { minSelections: 2, maxSelections: 2 },
  );

  expect(mealChoices(meal({ modifierGroups: [two] }), burger, { optionIds: [] })).toEqual({
    optionIds: ['souped', 'burgered'],
  });
});

test.each([
  ['more', 1600, drinks, 'for $2.50 more'],
  ['the same', 1350, drinks, 'for the same price'],
  ['less', 1300, drinks, 'for $0.50 less'],
  [
    'more, with a choice to make',
    1600,
    group('drinks', [option('cola'), option('tea')]),
    'for at least $2.50 more',
  ],
  ['less, with a choice to make', 1300, group('drinks', [option('cola'), option('tea')]), ''],
])('the meal costs %s than the item as it was chosen', (_, amount, drink, text) => {
  // The bacon costs the same alone and in the meal, where a burger costs 1.00 extra.
  const combo = meal({ price: usd(amount), modifierGroups: [mains(), drink] });

  expect(mealPrice(combo, burger, { optionIds: ['fries', 'bacon'] })).toBe(text);
});
