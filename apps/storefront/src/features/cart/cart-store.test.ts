import { act, renderHook } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import {
  addToCart,
  changeLine,
  maxLines,
  removeLine,
  setQuantity,
  swapOne,
  useCart,
} from './cart-store';

const price = { amount: 1450, currency: 'USD' };
const burger = { menuItemId: 'b1', name: 'Harbor burger', optionIds: ['rings', 'bacon'], price };
const key = 'storefront-cart:chicago';
const cartOf = (slug = 'chicago') => renderHook(() => useCart(slug)).result;

afterEach(() => {
  vi.restoreAllMocks();
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
});

test('the same dish with the same choices is one line, whatever order they were made in', () => {
  const cart = cartOf();

  act(() => {
    addToCart('chicago', burger);
    addToCart('chicago', { ...burger, optionIds: ['bacon', 'rings'] });
    addToCart('chicago', { ...burger, optionIds: [] });
  });

  expect(cart.current.map(({ optionIds, quantity }) => [optionIds, quantity])).toEqual([
    [['bacon', 'rings'], 2],
    [[], 1],
  ]);
});

test('each store has a cart of its own, kept in the browser', () => {
  const [chicago, austin] = [cartOf(), cartOf('austin')];

  act(() => void addToCart('chicago', burger));

  expect(chicago.current).toHaveLength(1);
  expect(austin.current).toHaveLength(0);
  expect(localStorage.getItem(key)).toContain('Harbor burger');
});

test('a quantity stays from 1 to 50, and a line can be removed', () => {
  const cart = cartOf();
  act(() => void addToCart('chicago', burger));
  const line = cart.current[0]!.key;

  act(() => setQuantity('chicago', line, 51));
  expect(cart.current[0]!.quantity).toBe(50);
  act(() => {
    expect(addToCart('chicago', burger)).toBe('quantity');
  });
  expect(cart.current[0]!.quantity).toBe(50);
  act(() => setQuantity('chicago', line, 0));
  expect(cart.current[0]!.quantity).toBe(1);
  act(() => removeLine('chicago', line));
  expect(cart.current).toEqual([]);
});

test('a line changed to the choices of another one joins it', () => {
  const cart = cartOf();
  act(() => {
    addToCart('chicago', burger);
    addToCart('chicago', { ...burger, optionIds: ['rings'] });
  });
  act(() => setQuantity('chicago', cart.current[0]!.key, 3));

  act(() => void changeLine('chicago', cart.current[1]!.key, burger));

  expect(cart.current.map(({ quantity }) => quantity)).toEqual([4]);
  act(() => void changeLine('chicago', cart.current[0]!.key, { ...burger, optionIds: ['egg'] }));
  expect(cart.current.map(({ optionIds, quantity }) => [optionIds, quantity])).toEqual([
    [['egg'], 4],
  ]);
});

test('lines that would join into more than 50 stay apart', () => {
  const cart = cartOf();
  act(() => {
    addToCart('chicago', burger);
    addToCart('chicago', { ...burger, optionIds: [] });
  });
  act(() => setQuantity('chicago', cart.current[0]!.key, 50));

  act(() => {
    expect(changeLine('chicago', cart.current[1]!.key, burger)).toBe('quantity');
  });

  expect(cart.current.map(({ quantity }) => quantity)).toEqual([50, 1]);
});

test('a full cart takes more of what it has, and nothing new', () => {
  const cart = cartOf();
  act(() => {
    for (let i = 0; i < maxLines; i++) {
      expect(addToCart('chicago', { ...burger, menuItemId: `b${i}` })).toBeNull();
    }
  });

  act(() => {
    expect(addToCart('chicago', { ...burger, menuItemId: 'new' })).toBe('lines');
    expect(addToCart('chicago', { ...burger, menuItemId: 'b1' })).toBeNull();
  });

  expect(cart.current).toHaveLength(maxLines);
  expect(cart.current[1]!.quantity).toBe(2);
});

test('another tab changes the cart here too', () => {
  const cart = cartOf();

  act(() => {
    localStorage.setItem(
      key,
      JSON.stringify([{ ...burger, optionIds: ['rings'], key: 'x', quantity: 2 }]),
    );
    window.dispatchEvent(new StorageEvent('storage', { key }));
  });

  expect(cart.current).toMatchObject([{ menuItemId: 'b1', quantity: 2 }]);
});

test.each(['{', 'null', '{"a":1}', '[1]', '[{"menuItemId":"b1"}]'])(
  'a stored cart that reads %s is an empty one',
  (stored) => {
    localStorage.setItem(key, stored);
    window.dispatchEvent(new StorageEvent('storage', { key }));

    expect(cartOf().current).toEqual([]);
  },
);

test('a page brought back from history reads the cart again', () => {
  const cart = cartOf();
  localStorage.setItem(key, JSON.stringify([{ ...burger, key: 'x', quantity: 2 }]));

  act(() => {
    window.dispatchEvent(Object.assign(new Event('pageshow'), { persisted: true }));
  });

  expect(cart.current).toHaveLength(1);
});

test('a damaged line is left out and the others stay', () => {
  localStorage.setItem(
    key,
    JSON.stringify([
      { ...burger, key: 'x', quantity: 2 },
      { key: 'y' },
      { ...burger, key: 'z', quantity: 0 },
    ]),
  );
  window.dispatchEvent(new StorageEvent('storage', { key }));

  expect(cartOf().current.map((line) => line.key)).toEqual(['x']);
});

test('a browser that stores nothing still has a cart while the page is open', () => {
  vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
    throw new Error('blocked');
  });
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
    throw new Error('blocked');
  });
  const cart = cartOf();

  act(() => void addToCart('chicago', burger));

  expect(cart.current).toHaveLength(1);
});

test('a combo is one line for each way its parts are made, and the choices of parts are kept', () => {
  const cart = cartOf();
  const meal = { menuItemId: 'm1', name: 'Meal', optionIds: ['burger', 'cola'], price };
  const plain = { ...meal, parts: [{ optionId: 'burger', optionIds: ['no-pickles', 'medium'] }] };

  act(() => {
    addToCart('chicago', meal);
    addToCart('chicago', plain);
    addToCart('chicago', {
      ...plain,
      parts: [{ optionId: 'burger', optionIds: ['medium', 'no-pickles'] }],
    });
  });

  expect(cart.current.map(({ parts, quantity }) => [parts, quantity])).toEqual([
    [undefined, 1],
    [[{ optionId: 'burger', optionIds: ['medium', 'no-pickles'] }], 2],
  ]);
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
  expect(cartOf().current).toHaveLength(2);
});

test('a line whose parts are no longer readable is left out', () => {
  const line = { ...burger, key: 'x', quantity: 1 };
  localStorage.setItem(
    key,
    JSON.stringify([line, { ...line, key: 'y', parts: [{ optionId: 1 }] }]),
  );
  window.dispatchEvent(new StorageEvent('storage', { key: null }));

  expect(cartOf().current.map((kept) => kept.key)).toEqual(['x']);
});

test('a meal takes the place of one of its dish, also in a full cart', () => {
  const cart = cartOf();
  const meal = { ...burger, menuItemId: 'm1', name: 'Burger meal', optionIds: [] };
  act(() => {
    addToCart('chicago', burger);
    addToCart('chicago', burger);
    expect(swapOne('chicago', burger, meal)).toBeNull();
  });
  expect(cart.current.map(({ name, quantity }) => [name, quantity])).toEqual([
    ['Harbor burger', 1],
    ['Burger meal', 1],
  ]);

  act(() => {
    for (let number = 2; number < maxLines; number++) {
      addToCart('chicago', { ...burger, menuItemId: `x${number}` });
    }
    expect(swapOne('chicago', burger, { ...meal, menuItemId: 'm2' })).toBeNull();
  });
  expect(cart.current).toHaveLength(maxLines);
  expect(cart.current.some(({ menuItemId }) => menuItemId === 'b1')).toBe(false);

  act(() => {
    setQuantity('chicago', cart.current[1]!.key, 2);
    expect(swapOne('chicago', { ...burger, menuItemId: 'x2' }, { ...meal, menuItemId: 'm3' })).toBe(
      'lines',
    );
  });
  expect(cart.current[1]!.quantity).toBe(2);
});
