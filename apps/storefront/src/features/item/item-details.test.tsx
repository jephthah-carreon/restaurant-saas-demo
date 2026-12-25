import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const option = (id: string, name: string, delta: number, extra = {}) => ({
  id,
  name,
  priceDelta: { amount: delta, currency: 'USD' },
  isDefault: false,
  isSoldOut: false,
  ...extra,
});
const side = {
  id: 'side',
  name: 'Choose a side',
  minSelections: 1,
  maxSelections: 1,
  freeSelections: 0,
  options: [option('fries', 'Fries', 0, { isDefault: true }), option('rings', 'Onion rings', 200)],
};
const extras = {
  id: 'extras',
  name: 'Add extras',
  minSelections: 0,
  maxSelections: 2,
  freeSelections: 0,
  options: [
    option('cheddar', 'Cheddar', 150),
    option('bacon', 'Smoked bacon', 250),
    option('egg', 'Fried egg', 175),
    option('avocado', 'Avocado', 200, { isSoldOut: true }),
  ],
};
const burger = {
  id: 'b1',
  name: 'Harbor burger',
  description: 'Two beef patties.',
  price: { amount: 1450, currency: 'USD' },
  dietaryTags: [],
  image: null,
  isSoldOut: false,
  modifierGroups: [side, extras] as unknown[],
};

function open(path: string, items: unknown[] = [burger], pricesIncludeTax = false) {
  let current = items;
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
        orderTypes: ['pickup'],
        currency: 'USD',
        pricesIncludeTax,
        categories: [{ id: 'c1', name: 'Burgers', itemIds: ['b1'] }],
        items: current,
        parts: [],
      }),
    ),
  );
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return {
    history,
    refresh: async (next: unknown[]) => {
      current = next;
      await act(() => queryClient.refetchQueries({ queryKey: ['menu'] }));
    },
  };
}

test('choices change the price, and an optional group stops at its maximum', async () => {
  const user = userEvent.setup();
  const { history } = open('/chicago');
  await user.click(await screen.findByRole('link', { name: 'Harbor burger' }, wait));

  const dialog = within(await screen.findByRole('dialog', { name: 'Harbor burger' }));
  expect(history.location.search).toBe('?item=b1');
  expect(dialog.getByRole('status')).toHaveTextContent('$14.50 before tax');
  expect(dialog.getByRole('radio', { name: 'Fries' })).toBeChecked();
  expect(dialog.queryByRole('radio', { name: 'None' })).toBeNull();

  await user.click(dialog.getByRole('radio', { name: 'Onion rings +$2.00' }));
  await user.click(dialog.getByRole('checkbox', { name: 'Cheddar +$1.50' }));
  await user.click(dialog.getByRole('checkbox', { name: 'Smoked bacon +$2.50' }));

  expect(dialog.getByRole('status')).toHaveTextContent('$20.50 before tax');
  expect(dialog.getByRole('checkbox', { name: 'Fried egg +$1.75' })).toBeDisabled();
  await user.click(dialog.getByRole('checkbox', { name: 'Cheddar +$1.50' }));
  expect(dialog.getByRole('checkbox', { name: 'Fried egg +$1.75' })).toBeEnabled();
  expect(dialog.getByRole('checkbox', { name: 'Avocado Sold out' })).toBeDisabled();
});

test('closing goes back to the menu, with focus on the dish', async () => {
  const user = userEvent.setup();
  const { history } = open('/chicago');
  await user.click(await screen.findByRole('link', { name: 'Harbor burger' }, wait));

  await user.click(await screen.findByRole('button', { name: 'Close' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(history.location.search).toBe('');
  // Opening a dish and closing it leaves nothing behind for Back.
  expect(history.location.state.__TSR_index).toBe(0);
  await waitFor(() => expect(screen.getByRole('link', { name: 'Harbor burger' })).toHaveFocus());
});

test('a required group says so until something is chosen', async () => {
  const user = userEvent.setup();
  const sauces = { ...extras, id: 'sauce', name: 'Choose a sauce', minSelections: 1 };
  open('/chicago?item=b1', [{ ...burger, modifierGroups: [sauces] }]);

  const status = await screen.findByRole('status', {}, wait);
  expect(status).toHaveTextContent('Still to choose: Choose a sauce');
  await user.click(screen.getByRole('checkbox', { name: 'Cheddar +$1.50' }));
  expect(status).not.toHaveTextContent('Still to choose');
});

test('an optional choice of one can be undone', async () => {
  const user = userEvent.setup();
  open('/chicago?item=b1', [{ ...burger, modifierGroups: [{ ...extras, maxSelections: 1 }] }]);

  const none = await screen.findByRole('radio', { name: 'None' }, wait);
  expect(none).toBeChecked();
  await user.click(screen.getByRole('radio', { name: 'Cheddar +$1.50' }));
  expect(screen.getByRole('status')).toHaveTextContent('$16.00');
  await user.click(none);
  expect(screen.getByRole('status')).toHaveTextContent('$14.50');
});

test('a choice that sells out while it is open is undone', async () => {
  const user = userEvent.setup();
  const { refresh } = open('/chicago?item=b1');
  await user.click(await screen.findByRole('radio', { name: 'Onion rings +$2.00' }, wait));

  const [fries, rings] = side.options;
  await refresh([
    { ...burger, modifierGroups: [{ ...side, options: [fries, { ...rings, isSoldOut: true }] }] },
  ]);

  expect(await screen.findByRole('radio', { name: 'Onion rings Sold out' })).toBeDisabled();
  expect(screen.getByRole('status')).toHaveTextContent('$14.50');
  expect(screen.getByRole('status')).toHaveTextContent('Still to choose: Choose a side');
});

test('a choice that comes back in stock is not chosen again by itself', async () => {
  const user = userEvent.setup();
  const { refresh } = open('/chicago?item=b1');
  await user.click(await screen.findByRole('radio', { name: 'Onion rings +$2.00' }, wait));
  const [fries, rings] = side.options;
  await refresh([
    { ...burger, modifierGroups: [{ ...side, options: [fries, { ...rings, isSoldOut: true }] }] },
  ]);
  await screen.findByRole('radio', { name: 'Onion rings Sold out' });

  await refresh([burger]);

  expect(await screen.findByRole('radio', { name: 'Onion rings +$2.00' })).not.toBeChecked();
  expect(screen.getByRole('status')).toHaveTextContent('$14.50');
});

test('a dish that sells out while it is open says so with its price', async () => {
  const { refresh } = open('/chicago?item=b1');
  const status = await screen.findByRole('status', {}, wait);
  expect(status).not.toHaveTextContent('Sold out');

  await refresh([{ ...burger, isSoldOut: true }]);

  await waitFor(() => expect(status).toHaveTextContent('Sold out'));
});

test('a dish that leaves the menu closes and stays closed', async () => {
  const { history, refresh } = open('/chicago?item=b1');
  await screen.findByRole('dialog', {}, wait);

  await refresh([]);
  await waitFor(() => expect(history.location.search).toBe(''));
  await refresh([burger]);

  expect(await screen.findByRole('link', { name: 'Harbor burger' })).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('a shared link to a dish closes to its menu', async () => {
  const { history } = open('/chicago?item=b1');

  await userEvent.click(await screen.findByRole('button', { name: 'Close' }, wait));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(history.location.href).toBe('/chicago');
});

test('Australian prices are marked as including GST', async () => {
  open('/chicago?item=b1', [burger], true);

  expect(await screen.findByRole('status', {}, wait)).toHaveTextContent('including GST');
  expect(screen.getByText('Prices include GST.')).toBeInTheDocument();
});

test('a dish that is not on the menu opens nothing', async () => {
  open('/chicago?item=gone');

  expect(await screen.findByRole('link', { name: 'Harbor burger' }, wait)).toBeVisible();
  expect(screen.queryByRole('dialog')).toBeNull();
});
