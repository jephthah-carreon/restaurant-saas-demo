import { expect, test } from 'vitest';
import type { ModifierGroup } from '../menu/menu-query';
import {
  askedOf,
  choicesOf,
  chosenIn,
  hintFor,
  missingFrom,
  priceOf,
  selectionOf,
  startingSelection,
} from './selection';

const usd = (amount: number) => ({ amount, currency: 'USD' });
const option = (id: string, delta = 0, extra: Partial<ModifierGroup['options'][number]> = {}) => ({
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

const cooked = group({
  id: 'cooked',
  name: 'How cooked?',
  minSelections: 1,
  maxSelections: 1,
  options: [option('medium', 0, { isDefault: true }), option('well')],
});
const part = (menuItemId: string, modifierGroups: ModifierGroup[]) => ({
  menuItemId,
  dietaryTags: [],
  modifierGroups,
});
const meal = {
  price: usd(1600),
  modifierGroups: [
    group({
      id: 'main',
      name: 'Choose a burger',
      minSelections: 1,
      maxSelections: 1,
      options: [
        option('burger', 0, { isDefault: true, part: part('b1', [cooked, group({ id: 'more' })]) }),
        option('smokehouse', 200, { part: part('b2', [cooked]) }),
      ],
    }),
    group({
      id: 'drink',
      name: 'Drink',
      minSelections: 1,
      maxSelections: 1,
      options: [option('cola', 0, { part: part('c1', []) })],
    }),
  ],
};

test('a combo asks for the choices of the parts that are chosen, each under its own name', () => {
  const start = startingSelection(meal.modifierGroups);

  expect(askedOf(meal.modifierGroups, start).map(({ name }) => name)).toEqual([
    'Choose a burger',
    'burger: How cooked?',
    'burger: Extras',
    'Drink',
  ]);
  const other = { ...start, main: ['smokehouse'], 'smokehouse/cooked': [] };
  expect(missingFrom(askedOf(meal.modifierGroups, other), other).map(({ name }) => name)).toEqual([
    'smokehouse: How cooked?',
  ]);
});

test('a part there is no other choice than starts chosen', () => {
  expect(startingSelection(meal.modifierGroups).drink).toEqual(['cola']);
  const optional = group({ id: 'dip', options: [option('mayo')] });
  const gone = group({
    id: 'bun',
    minSelections: 1,
    options: [option('rye', 0, { isSoldOut: true, part: part('r1', []) })],
  });
  const plain = group({ id: 'side', minSelections: 1, options: [option('rings', 200)] });
  expect(startingSelection([optional, gone, plain])).toEqual({ dip: [], bun: [], side: [] });
});

test('only the choices of chosen parts count for the price and go in the cart', () => {
  const selection = {
    ...startingSelection(meal.modifierGroups),
    'burger/more': ['bacon'],
    'smokehouse/cooked': ['well'],
  };

  expect(priceOf(meal, selection)).toEqual(usd(1850));
  const choices = choicesOf(meal.modifierGroups, selection);
  expect(choices).toEqual({
    optionIds: ['burger', 'cola'],
    parts: [{ optionId: 'burger', optionIds: ['medium', 'bacon'] }],
  });
  const again = selectionOf(meal.modifierGroups, choices);
  expect(choicesOf(meal.modifierGroups, again)).toEqual(choices);
  expect(priceOf(meal, { ...selection, main: ['smokehouse'] })).toEqual(usd(1800));
});

test('a saved combo starts with a fixed part that came later, and defaults for a part it did not have', () => {
  const saved = selectionOf(meal.modifierGroups, { optionIds: ['smokehouse'] });

  expect(saved.drink).toEqual(['cola']);
  expect(saved['smokehouse/cooked']).toEqual([]);
  expect(saved['burger/cooked']).toEqual(['medium']);
});

test('the same dish twice in a combo is told apart by its group', () => {
  const [main] = meal.modifierGroups;
  const twice = [main!, { ...main!, id: 'second', name: 'Second burger' }];

  expect(askedOf(twice, startingSelection(twice)).map(({ name }) => name)).toEqual([
    'Choose a burger',
    'Choose a burger, burger: How cooked?',
    'Choose a burger, burger: Extras',
    'Second burger',
    'Second burger, burger: How cooked?',
    'Second burger, burger: Extras',
  ]);
});
