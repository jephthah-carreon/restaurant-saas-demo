import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
});

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const option = (id: string, name: string, extra = {}) => ({
  id,
  name,
  priceDelta: usd(0),
  isDefault: false,
  isSoldOut: false,
  partId: null,
  ...extra,
});
const one = (id: string, name: string, options: unknown[]) => ({
  id,
  name,
  minSelections: 1,
  maxSelections: 1,
  freeSelections: 0,
  options,
});
const holds = {
  ...one('holds', 'Leave out', [option('pickles', 'No pickles')]),
  minSelections: 0,
  maxSelections: null,
};

// What was asked is remembered while the page is open, so every test has a burger of its own.
let made = 0;
function dishes() {
  const id = `b${++made}`;
  const dish = { description: null, dietaryTags: [], image: null, isSoldOut: false };
  const burger = {
    ...dish,
    id,
    name: 'Burger',
    price: usd(1450),
    mealComboId: 'm1',
    modifierGroups: [holds],
  };
  const meal = {
    ...dish,
    id: 'm1',
    name: 'Burger meal',
    price: usd(1600),
    mealComboId: null,
    modifierGroups: [
      one('main', 'Main', [option('burger', 'Burger', { partId: id })]),
      one('drink', 'Drink', [option('cola', 'Cola', { isDefault: true }), option('tea', 'Tea')]),
    ],
  };
  return { burger, meal };
}

function open(itemId: string, items: unknown[]) {
  let current = items;
  let orderTypes = ['pickup'];
  vi.stubGlobal('fetch', () =>
    Promise.resolve(
      Response.json({
        restaurantName: 'Harbor Grill',
        stores: [],
        store: {
          slug: 'chicago',
          name: 'Harbor Grill Chicago',
          timeZone: 'America/Chicago',
          isOpen: true,
          opensAt: null,
        },
        orderTypes,
        currency: 'USD',
        pricesIncludeTax: false,
        categories: [{ id: 'c1', name: 'Burgers', itemIds: [itemId] }],
        items: current,
        parts: [{ menuItemId: itemId, dietaryTags: [], modifierGroups: [holds] }],
      }),
    ),
  );
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [`/chicago?item=${itemId}`] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return {
    refresh: async (next: unknown[], types = orderTypes) => {
      current = next;
      orderTypes = types;
      await act(() => queryClient.refetchQueries({ queryKey: ['menu'] }));
    },
  };
}

const cart = () =>
  (
    JSON.parse(localStorage.getItem('storefront-cart:chicago') ?? '[]') as {
      name: string;
      quantity: number;
      optionIds: string[];
      parts?: unknown;
    }[]
  ).map(({ name, quantity, optionIds, parts }) => ({ name, quantity, optionIds, parts }));
const plain = { name: 'Burger', quantity: 1, optionIds: ['pickles'], parts: undefined };

/** Adds the burger without pickles, and answers what is asked then. */
async function add(user: ReturnType<typeof userEvent.setup>) {
  const dialog = await screen.findByRole('dialog', { name: 'Burger' }, wait);
  await user.click(within(dialog).getByRole('checkbox', { name: 'No pickles' }));
  await user.click(within(dialog).getByRole('button', { name: 'Add to cart' }));
  return screen.findByRole('dialog', { name: 'Make it a meal?' });
}

test('saying no keeps the item, and it is asked once', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  const prompt = await add(user);
  expect(within(prompt).getByRole('heading', { name: 'Make it a meal?' })).toHaveFocus();
  expect(within(prompt).getByRole('heading')).toHaveAccessibleDescription(
    'Burger is in your cart. You can have it as Burger meal for $1.50 more.',
  );
  await user.click(within(prompt).getByRole('button', { name: 'No thanks' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(cart()).toEqual([plain]);

  await user.click(screen.getByRole('link', { name: 'Burger' }));
  const again = await screen.findByRole('dialog', { name: 'Burger' });
  await user.click(within(again).getByRole('checkbox', { name: 'No pickles' }));
  await user.click(within(again).getByRole('button', { name: 'Add to cart' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(cart()).toEqual([{ ...plain, quantity: 2 }]);
});

test('saying yes opens the meal with the item as it was chosen, which takes its place', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  await user.click(within(await add(user)).getByRole('button', { name: 'Make it a meal' }));
  const dialog = await screen.findByRole('dialog', { name: 'Burger meal' });
  expect(within(dialog).getByRole('heading', { name: 'Burger meal' })).toHaveFocus();
  expect(within(dialog).getByRole('checkbox', { name: 'No pickles' })).toBeChecked();
  expect(within(dialog).getByRole('radio', { name: 'Cola' })).toBeChecked();
  await user.click(within(dialog).getByRole('radio', { name: 'Tea' }));
  await user.click(within(dialog).getByRole('button', { name: 'Add to cart' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByText('Burger meal is in your cart. Items in it: 1.')).toBeInTheDocument();
  expect(cart()).toEqual([
    {
      name: 'Burger meal',
      quantity: 1,
      optionIds: ['burger', 'tea'],
      parts: [{ optionId: 'burger', optionIds: ['pickles'] }],
    },
  ]);
});

test('what opens in the place of a button takes no press meant for that button', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  const accept = within(await add(user)).getByRole('button', { name: 'Make it a meal' });
  expect(accept.closest('.pointer-events-none')).not.toBeNull();
  await waitFor(() => expect(accept.closest('.pointer-events-none')).toBeNull());
  await user.click(accept);

  const main = within(await screen.findByRole('dialog', { name: 'Burger meal' })).getByRole(
    'radio',
    { name: 'Cola' },
  );
  expect(main.closest('.pointer-events-none')).not.toBeNull();
  await waitFor(() => expect(main.closest('.pointer-events-none')).toBeNull());
});

test('a press beside the question leaves it open', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  await add(user);
  await user.click(document.body);

  expect(screen.getByRole('dialog', { name: 'Make it a meal?' })).toBeInTheDocument();
});

test.each(['question', 'meal'])('leaving the %s keeps the item', async (step) => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  const prompt = await add(user);
  if (step === 'meal') {
    await user.click(within(prompt).getByRole('button', { name: 'Make it a meal' }));
    await screen.findByRole('dialog', { name: 'Burger meal' });
  }

  await user.keyboard('{Escape}');

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(cart()).toEqual([plain]);
});

test('a meal that cannot be had is not offered', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, { ...meal, isSoldOut: true }]);

  const dialog = await screen.findByRole('dialog', { name: 'Burger' }, wait);
  await user.click(within(dialog).getByRole('button', { name: 'Add to cart' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(cart()).toHaveLength(1);
});

test('the question goes away when the meal sells out', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  const { refresh } = open(burger.id, [burger, meal]);

  await add(user);
  await refresh([
    { ...burger, mealComboId: null },
    { ...meal, isSoldOut: true },
  ]);

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(cart()).toEqual([plain]);
});

test('a meal that sells out while it is chosen says so', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  const { refresh } = open(burger.id, [burger, meal]);

  await user.click(within(await add(user)).getByRole('button', { name: 'Make it a meal' }));
  await refresh([
    { ...burger, mealComboId: null },
    { ...meal, isSoldOut: true },
  ]);

  const dialog = screen.getByRole('dialog', { name: 'Burger meal' });
  await waitFor(() => expect(within(dialog).getByRole('status')).toHaveTextContent('Sold out'));
  expect(within(dialog).getByRole('button', { name: 'Add to cart' })).toBeDisabled();
});

test('a store that stops taking orders takes no meal either', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  const { refresh } = open(burger.id, [burger, meal]);

  await user.click(within(await add(user)).getByRole('button', { name: 'Make it a meal' }));
  await refresh([burger, meal], []);

  const dialog = screen.getByRole('dialog', { name: 'Burger meal' });
  await waitFor(() =>
    expect(within(dialog).queryByRole('button', { name: 'Add to cart' })).toBeNull(),
  );
});

test('a meal that no longer fits in the cart says why', async () => {
  const user = userEvent.setup();
  const { burger, meal } = dishes();
  open(burger.id, [burger, meal]);

  await user.click(within(await add(user)).getByRole('button', { name: 'Make it a meal' }));
  const dialog = await screen.findByRole('dialog', { name: 'Burger meal' });
  // Another tab filled the cart, and took the burger out of it.
  const lines = Array.from({ length: 20 }, (_, number) => ({
    menuItemId: `x${number}`,
    name: 'Soup',
    optionIds: [],
    price: usd(900),
    key: `x${number}:`,
    quantity: 1,
  }));
  act(() => {
    localStorage.setItem('storefront-cart:chicago', JSON.stringify(lines));
    window.dispatchEvent(new StorageEvent('storage', { key: 'storefront-cart:chicago' }));
  });
  await user.click(within(dialog).getByRole('button', { name: 'Add to cart' }));

  expect(within(dialog).getByRole('status')).toHaveTextContent('Your cart is full.');
  expect(cart()).toHaveLength(20);
});
