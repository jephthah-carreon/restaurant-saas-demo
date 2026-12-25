import { expect, test } from 'vitest';
import type { ModifierGroup } from '../menu/menu-query';
import { chosenIn, hintFor, missingFrom, priceOf, startingSelection } from './selection';

const usd = (amount: number) => ({ amount, currency: 'USD' });
const option = (
  id: string,
  delta = 0,
  extra: { isDefault?: boolean; isSoldOut?: boolean } = {},
) => ({
  id,
  name: id,
  priceDelta: usd(delta),
  isDefault: false,
  isSoldOut: false,
  part: null,
  ...extra,
});
const group = (extra: Partial<ModifierGroup>): ModifierGroup => ({
  id: 'g',
  name: 'Extras',
  minSelections: 0,
  maxSelections: null,
  freeSelections: 0,
  options: [option('cheddar', 150), option('bacon', 250), option('avocado', 200)],
  ...extra,
});

test('each choice adds its price', () => {
  const item = { price: usd(1450), modifierGroups: [group({})] };

  expect(priceOf(item, {})).toEqual(usd(1450));
  expect(priceOf(item, { g: ['cheddar', 'bacon'] })).toEqual(usd(1850));
});

test('the dearest choices are the free ones, in whatever order they were made', () => {
  const item = { price: usd(1450), modifierGroups: [group({ freeSelections: 1 })] };

  expect(priceOf(item, { g: ['bacon'] })).toEqual(usd(1450));
  expect(priceOf(item, { g: ['cheddar', 'bacon'] })).toEqual(usd(1600));
  expect(priceOf(item, { g: ['bacon', 'cheddar'] })).toEqual(usd(1600));
});

test('a choice that sold out since it was made no longer counts', () => {
  const extras = group({
    minSelections: 1,
    options: [option('bacon', 250, { isSoldOut: true }), option('cheddar', 150)],
  });

  expect(chosenIn(extras, { g: ['bacon'] })).toEqual([]);
  expect(priceOf({ price: usd(1450), modifierGroups: [extras] }, { g: ['bacon'] })).toEqual(
    usd(1450),
  );
  expect(missingFrom([extras], { g: ['bacon'] })).toEqual([extras]);
});

test('more choices than a lowered maximum count as none, and are asked for again', () => {
  const extras = group({ minSelections: 1, maxSelections: 2 });
  const three = { g: ['cheddar', 'bacon', 'avocado'] };

  expect(chosenIn(extras, three)).toEqual([]);
  expect(missingFrom([extras], three)).toEqual([extras]);
  expect(chosenIn(extras, { g: ['cheddar', 'bacon'] })).toHaveLength(2);
});

test('a dish starts with its default choices', () => {
  const side = group({ options: [option('fries', 0, { isDefault: true }), option('salad', 150)] });

  expect(startingSelection([side])).toEqual({ g: ['fries'] });
  expect(startingSelection([group({ id: 'x' })])).toEqual({ x: [] });
});

test('a group is missing until its minimum is chosen', () => {
  const sauces = group({ minSelections: 2 });

  expect(missingFrom([sauces], { g: ['cheddar'] })).toEqual([sauces]);
  expect(missingFrom([sauces], { g: ['cheddar', 'bacon'] })).toEqual([]);
});

test.each([
  [0, null, 0, 'Optional'],
  [0, 1, 0, 'Optional, choose 1'],
  [0, 4, 0, 'Optional, choose up to 4'],
  [1, 1, 0, 'Required, choose 1'],
  [1, 2, 0, 'Required, choose 1 to 2'],
  [2, null, 0, 'Required, choose at least 2'],
  [0, null, 2, 'Optional. 2 are free'],
  [0, 4, 1, 'Optional, choose up to 4. 1 is free'],
  [0, 1, 3, 'Optional, choose 1. 1 is free'],
])(
  'limits of %s to %s with %s free read as "%s"',
  (minSelections, maxSelections, freeSelections, text) => {
    expect(hintFor({ minSelections, maxSelections, freeSelections })).toBe(text);
  },
);
