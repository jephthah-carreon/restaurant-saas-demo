import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const option = (id: string, name: string, delta: number, isSoldOut = false) => ({
  id,
  name,
  priceDelta: usd(delta),
  isDefault: id === 'fries',
  isSoldOut,
});
const side = {
  id: 'side',
  name: 'Choose a side',
  minSelections: 1,
  maxSelections: 1,
  freeSelections: 0,
  options: [option('fries', 'Fries', 0), option('rings', 'Onion rings', 200)],
};
const burger = {
  id: 'b1',
  name: 'Harbor burger',
  description: null,
  price: usd(1450),
  dietaryTags: [],
  image: null,
  isSoldOut: false,
  modifierGroups: [side],
};
const soup = { ...burger, id: 's1', name: 'Soup', price: usd(600), modifierGroups: [] };
const store = {
  slug: 'chicago',
  name: 'Harbor Grill Chicago',
  timeZone: 'America/Chicago',
  isOpen: true,
  opensAt: null,
};

interface Asked {
  orderType: string;
  lines: {
    menuItemId: string;
    quantity: number;
    optionIds: string[];
    parts?: { optionId: string; optionIds: string[] }[];
  }[];
}

/** Stands in for the API's prices with ones no sum in the browser could give, so a total on screen came from here. */
const quote = ({ lines }: Asked, extra: Record<string, unknown> = {}, line = {}) => ({
  pricesIncludeTax: false,
  lines: lines.map(({ menuItemId, quantity, optionIds }) => ({
    menuItemId,
    name: menuItemId === 'b1' ? 'Harbor burger' : 'Soup',
    quantity,
    options: optionIds.map((id) => ({
      id,
      name: id === 'rings' ? 'Onion rings' : 'Fries',
      price: usd(0),
      isSoldOut: false,
    })),
    parts: [] as unknown[],
    unitPrice: usd(menuItemId === 'b1' ? (optionIds.includes('rings') ? 1650 : 1450) : 600),
    total: usd(1111 * quantity),
    problem: null,
    ...line,
  })),
  subtotal: usd(7001),
  deliveryFee: null,
  tip: usd(0),
  taxes: [{ name: 'Illinois sales tax', rate: 0.105, amount: usd(702) }],
  tax: usd(702),
  total: usd(7703),
  problems: [],
  canBePlaced: true,
  tipPercentages: [],
  ...extra,
});

let answer: (asked: Asked) => unknown;
let asked: Asked[];
let menu: Record<string, unknown>;

beforeEach(() => {
  answer = quote;
  asked = [];
  menu = { store, orderTypes: ['pickup', 'delivery'], items: [burger, soup] };
  document.cookie = '__Host-XSRF-TOKEN=token; Secure; Path=/';
});

afterEach(() => {
  vi.unstubAllGlobals();
  localStorage.clear();
  window.dispatchEvent(new StorageEvent('storage', { key: null }));
});

function open(path: string, lines: unknown[] = []) {
  if (lines.length > 0) {
    localStorage.setItem('storefront-cart:chicago', JSON.stringify(lines));
    window.dispatchEvent(new StorageEvent('storage', { key: null }));
  }

  vi.stubGlobal('fetch', async (request: Request) => {
    const { pathname } = new URL(request.url);
    if (pathname.endsWith('/quote')) {
      const cart = (await request.json()) as Asked;
      asked.push(cart);
      const body = answer(cart);
      return body instanceof Response ? body : Response.json(body);
    }

    return Response.json({
      restaurantName: 'Harbor Grill',
      stores: [],
      currency: 'USD',
      pricesIncludeTax: false,
      categories: [{ id: 'c1', name: 'Mains', itemIds: ['b1', 's1'] }],
      ...menu,
    });
  });
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return {
    history,
    refresh: () => act(() => queryClient.refetchQueries()),
  };
}

const line = (
  menuItemId: string,
  name: string,
  optionIds: string[],
  quantity: number,
  price: number,
) => ({
  key: `${menuItemId}:${optionIds.join()}`,
  menuItemId,
  name,
  optionIds,
  quantity,
  price: usd(price),
});
const burgers = line('b1', 'Harbor burger', ['fries'], 2, 1450);
const soups = line('s1', 'Soup', [], 1, 600);
const lineOf = (name: string) =>
  within(screen.getAllByRole('listitem').find((row) => within(row).queryByText(name))!);

test('a dish goes in the cart with its choices, and the cart shows what the server says', async () => {
  const user = userEvent.setup();
  const { history } = open('/chicago');
  await user.click(await screen.findByRole('link', { name: 'Harbor burger' }, wait));
  await user.click(await screen.findByRole('radio', { name: 'Onion rings +$2.00' }));
  await user.click(screen.getByRole('button', { name: 'Add to cart' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByText('Harbor burger is in your cart. Items in it: 1.')).toBeInTheDocument();
  await user.click(screen.getByRole('link', { name: 'View cart, 1 item' }));

  expect(await screen.findByRole('heading', { level: 1, name: 'Your cart' })).toHaveFocus();
  expect(history.location.pathname).toBe('/chicago/cart');
  expect(await screen.findByText('$77.03')).toBeInTheDocument();
  expect(screen.getByText('$70.01')).toBeInTheDocument();
  expect(screen.getByText('$7.02')).toBeInTheDocument();
  expect(lineOf('Harbor burger').getByText('$11.11')).toBeInTheDocument();
  expect(lineOf('Harbor burger').getByText('Onion rings')).toBeInTheDocument();
  expect(asked).toEqual([
    { orderType: 'pickup', lines: [{ menuItemId: 'b1', quantity: 1, optionIds: ['rings'] }] },
  ]);
});

test('a dish with choices still to make, or sold out, cannot be added', async () => {
  const user = userEvent.setup();
  menu.items = [
    { ...burger, modifierGroups: [{ ...side, options: [option('rings', 'Onion rings', 200)] }] },
    { ...soup, isSoldOut: true },
  ];
  open('/chicago?item=b1');

  const add = await screen.findByRole('button', { name: 'Add to cart' }, wait);
  expect(add).toBeDisabled();
  await user.click(screen.getByRole('radio', { name: 'Onion rings +$2.00' }));
  expect(add).toBeEnabled();
  await user.click(screen.getByRole('button', { name: 'Close' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  await user.click(screen.getByRole('link', { name: 'Soup' }));
  expect(await screen.findByRole('button', { name: 'Add to cart' })).toBeDisabled();
});

test('a store that takes no online orders only shows its menu', async () => {
  menu.orderTypes = [];
  open('/chicago?item=b1', [burgers]);

  expect(await screen.findByRole('dialog', {}, wait)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add to cart' })).toBeNull();
  expect(screen.queryByText(/View cart/)).toBeNull();
});

test('a cart kept from before a store stopped taking orders says so', async () => {
  menu.orderTypes = [];
  open('/chicago/cart', [burgers]);

  expect(
    await screen.findByText('This store isn’t taking online orders right now.', {}, wait),
  ).toBeInTheDocument();
});

test('a quantity changes and a line goes away, each priced again', async () => {
  const user = userEvent.setup();
  open('/chicago/cart', [burgers, soups]);
  await screen.findByText('$22.22', {}, wait);

  await user.click(screen.getByRole('button', { name: 'One more Harbor burger' }));
  expect(lineOf('Harbor burger').queryByText('$22.22')).toBeNull();
  expect(await lineOf('Harbor burger').findByText('$33.33')).toBeInTheDocument();
  expect(asked.at(-1)!.lines[0]!.quantity).toBe(3);

  expect(screen.getByRole('button', { name: 'One fewer Soup' })).toHaveAttribute(
    'aria-disabled',
    'true',
  );
  await user.click(screen.getByRole('button', { name: 'Remove Soup' }));
  expect(screen.queryByText('Soup')).toBeNull();
  expect(screen.getByText('Soup was removed. Dishes left: 1.')).toBeInTheDocument();
  expect(screen.getByRole('listitem')).toHaveFocus();
  await waitFor(() => expect(asked.at(-1)!.lines).toHaveLength(1));

  await user.click(screen.getByRole('button', { name: 'Remove Harbor burger' }));
  expect(await screen.findByText('Your cart is empty.')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  expect(screen.getByRole('link', { name: 'Back to the menu' })).toHaveAttribute(
    'href',
    '/chicago',
  );
});

test('several quick changes ask for one price', async () => {
  const user = userEvent.setup();
  open('/chicago/cart', [burgers]);
  await screen.findByText('$22.22', {}, wait);

  const more = screen.getByRole('button', { name: 'One more Harbor burger' });
  await user.click(more);
  await user.click(more);
  await user.click(more);

  expect(await screen.findByText('$55.55')).toBeInTheDocument();
  expect(asked).toHaveLength(2);
});

test('the choices of a line can be changed', async () => {
  const user = userEvent.setup();
  open('/chicago/cart', [burgers]);
  await user.click(
    await screen.findByRole('button', { name: 'Change choices of Harbor burger' }, wait),
  );

  const dialog = within(await screen.findByRole('dialog', { name: 'Harbor burger' }));
  expect(dialog.getByRole('radio', { name: 'Fries' })).toBeChecked();
  await user.click(dialog.getByRole('radio', { name: 'Onion rings +$2.00' }));
  await user.click(dialog.getByRole('button', { name: 'Save choices' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(await lineOf('Harbor burger').findByText('Onion rings')).toBeInTheDocument();
  expect(asked.at(-1)!.lines).toEqual([{ menuItemId: 'b1', quantity: 2, optionIds: ['rings'] }]);
  expect(screen.queryByText(/The price was/)).toBeNull();
});

test('a price that changed since the dish was added is pointed out', async () => {
  answer = (cart) => quote(cart, {}, { unitPrice: usd(1500) });
  open('/chicago/cart', [burgers]);

  expect(
    await screen.findByText('The price was $14.50 and is now $15.00.', {}, wait),
  ).toBeInTheDocument();
});

test.each([
  ['soldOut', 'Sold out. Remove it to order the rest.'],
  ['notOnMenu', 'No longer on the menu. Remove it to order the rest.'],
  ['wrongChoices', 'This dish needs other choices. Change them or remove it to order the rest.'],
  [
    'choiceNotOffered',
    'A choice is no longer offered. Change your choices or remove it to order the rest.',
  ],
])('a line that is %s says so and has no price', async (problem, text) => {
  answer = (cart) =>
    quote(cart, { canBePlaced: false }, { problem, unitPrice: usd(0), total: usd(0), name: null });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText(text, {}, wait)).toBeInTheDocument();
  expect(screen.getByText('Harbor burger')).toBeInTheDocument();
  expect(screen.queryByText('$0.00')).toBeNull();
  // Nothing in this cart can be ordered, so it has no total either.
  expect(screen.queryByText('$77.03')).toBeNull();
});

test('a choice that sold out is named', async () => {
  answer = (cart) =>
    quote(
      cart,
      { canBePlaced: false },
      {
        problem: 'choiceSoldOut',
        options: [{ id: 'fries', name: 'Fries', price: usd(0), isSoldOut: true }],
      },
    );
  open('/chicago/cart', [burgers]);

  expect(
    await screen.findByText(
      'Fries is sold out. Change your choices or remove it to order the rest.',
      {},
      wait,
    ),
  ).toBeInTheDocument();
});

test('a closed store keeps the cart and its prices, and says when it opens', async () => {
  menu.store = { ...store, isOpen: false };
  answer = (cart) => quote(cart, { problems: ['storeClosed'], canBePlaced: false });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText('$77.03', {}, wait)).toBeInTheDocument();
  expect(
    screen.getByText('Closed. You can order when the store opens. Your cart is kept until then.'),
  ).toBeInTheDocument();
});

test('a cart over the limit says so', async () => {
  answer = (cart) => quote(cart, { problems: ['cartTooLarge'], canBePlaced: false });
  open('/chicago/cart', [burgers]);

  expect(
    await screen.findByText(
      'This is more than one online order can have. Remove something to order.',
      {},
      wait,
    ),
  ).toBeInTheDocument();
});

test('prices that do not load leave the cart, no total and a way to try again', async () => {
  const user = userEvent.setup();
  answer = () => Response.json({ code: 'request.rate_limited' }, { status: 429 });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText(/The prices didn’t load/, {}, wait)).toBeInTheDocument();
  expect(screen.getByText('Harbor burger')).toBeInTheDocument();
  expect(screen.queryByText('Total')).toBeNull();

  answer = quote;
  await user.click(screen.getByRole('button', { name: 'Try again' }));
  expect(await screen.findByText('$77.03')).toBeInTheDocument();
});

test('trying again keeps the focus on its button', async () => {
  const user = userEvent.setup();
  answer = () => Response.json({}, { status: 429 });
  open('/chicago/cart', [burgers]);
  const again = await screen.findByRole('button', { name: 'Try again' }, wait);

  await user.click(again);
  await waitFor(() => expect(asked).toHaveLength(2));

  expect(again).toHaveFocus();
});

test('prices that stop refreshing are marked as possibly old', async () => {
  const { refresh } = open('/chicago/cart', [burgers]);
  await screen.findByText('$77.03', {}, wait);

  answer = () => Response.json({}, { status: 429 });
  await refresh();

  expect(await screen.findByText('These prices may be out of date.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
});

test('a store that only delivers shows its fee in the cart', async () => {
  menu.orderTypes = ['delivery', 'dineIn'];
  answer = (cart) => quote(cart, { deliveryFee: usd(499) });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText('Delivery fee', {}, wait)).toBeInTheDocument();
  expect(screen.getByText('$4.99')).toBeInTheDocument();
  expect(screen.getByText('Any tip is added at checkout.')).toBeInTheDocument();
  expect(asked[0]!.orderType).toBe('delivery');
});

test('a surcharge has its own line in the cart', async () => {
  answer = (cart) =>
    quote(cart, { surcharge: { name: 'Sunday surcharge (10%)', amount: usd(700) } });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText('Sunday surcharge (10%)', {}, wait)).toBeInTheDocument();
  expect(screen.getByText('$7.00')).toBeInTheDocument();
});

test('a store that only takes orders at its tables has no cart here', async () => {
  menu.orderTypes = ['dineIn'];
  open('/chicago?item=b1');

  await screen.findByRole('dialog', {}, wait);
  expect(screen.queryByRole('button', { name: 'Add to cart' })).toBeNull();
});

test('a dish that cannot be added says why', async () => {
  const user = userEvent.setup();
  open('/chicago?item=b1', [{ ...burgers, key: 'b1:fries', quantity: 50 }]);

  await user.click(await screen.findByRole('button', { name: 'Add to cart' }, wait));

  expect(screen.getByRole('status')).toHaveTextContent('An order can have up to 50 of a dish.');
});

test('closing the choices goes back to their button', async () => {
  const user = userEvent.setup();
  open('/chicago/cart', [burgers]);
  const change = await screen.findByRole(
    'button',
    { name: 'Change choices of Harbor burger' },
    wait,
  );
  await user.click(change);
  await screen.findByRole('dialog');

  await user.keyboard('{Escape}');

  await waitFor(() => expect(change).toHaveFocus());
});

test('an Australian cart shows the GST inside its total', async () => {
  menu.pricesIncludeTax = true;
  answer = (cart) => quote(cart, { pricesIncludeTax: true });
  open('/chicago/cart', [burgers]);

  expect(await screen.findByText('Includes Illinois sales tax', {}, wait)).toBeInTheDocument();
});

const meal = {
  ...burger,
  id: 'm1',
  name: 'Burger meal',
  price: usd(1600),
  modifierGroups: [
    {
      ...side,
      id: 'main',
      name: 'Choose a burger',
      options: [
        {
          ...option('burger', 'Burger', 0),
          isDefault: true,
          part: {
            menuItemId: 'b1',
            dietaryTags: ['containsNuts'],
            modifierGroups: [
              {
                ...side,
                id: 'leave',
                name: 'Leave off',
                minSelections: 0,
                maxSelections: null,
                options: [option('no-pickles', 'No pickles', 0)],
              },
            ],
          },
        },
        {
          ...option('smoky', 'Smokehouse', 200, true),
          part: { menuItemId: 'b2', dietaryTags: [], modifierGroups: [] },
        },
      ],
    },
  ],
};
const partOf = (optionIds: string[], extra = {}) => ({
  optionId: 'burger',
  menuItemId: 'b1',
  name: 'Burger',
  price: usd(0),
  options: optionIds.map((id) => ({ id, name: 'No pickles', price: usd(0), isSoldOut: false })),
  isSoldOut: false,
  problem: null,
  ...extra,
});

test('a combo goes in the cart with the choices of its parts, which can be changed', async () => {
  const user = userEvent.setup();
  menu = {
    ...menu,
    items: [burger, soup, meal],
    categories: [{ id: 'c1', name: 'Meals', itemIds: ['m1'] }],
  };
  answer = (cart) =>
    quote(
      cart,
      {},
      {
        name: 'Burger meal',
        options: [],
        parts: [partOf(cart.lines[0]!.parts?.[0]?.optionIds ?? [])],
      },
    );
  open('/chicago');

  await user.click(await screen.findByRole('link', { name: 'Burger meal' }, wait));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByRole('radio', { name: 'Burger Contains nuts' })).toBeChecked();
  expect(dialog.getByRole('radio', { name: 'Smokehouse Sold out' })).toBeDisabled();
  await user.click(
    within(dialog.getByRole('group', { name: 'Burger: Leave off' })).getByRole('checkbox', {
      name: 'No pickles',
    }),
  );
  await user.click(dialog.getByRole('button', { name: 'Add to cart' }));
  await user.click(await screen.findByRole('link', { name: 'View cart, 1 item' }));

  expect(await screen.findByText('Burger, No pickles', {}, wait)).toBeVisible();
  expect(asked.at(-1)!.lines).toEqual([
    {
      menuItemId: 'm1',
      quantity: 1,
      optionIds: ['burger'],
      parts: [{ optionId: 'burger', optionIds: ['no-pickles'] }],
    },
  ]);

  await user.click(screen.getByRole('button', { name: 'Change choices of Burger meal' }));
  const change = within(await screen.findByRole('dialog'));
  expect(change.getByRole('checkbox', { name: 'No pickles' })).toBeChecked();
  await user.click(change.getByRole('checkbox', { name: 'No pickles' }));
  await user.click(change.getByRole('button', { name: 'Save choices' }));

  await waitFor(() =>
    expect(asked.at(-1)!.lines).toEqual([{ menuItemId: 'm1', quantity: 1, optionIds: ['burger'] }]),
  );
});

test.each([
  [{ isSoldOut: true }, 'choiceSoldOut', /^Burger is sold out\. Change your choices/],
  [
    {
      problem: 'choiceSoldOut',
      options: [{ id: 'no-pickles', name: 'No pickles', price: usd(0), isSoldOut: true }],
    },
    'choiceSoldOut',
    /^No pickles is sold out\. Change your choices/,
  ],
  [{ problem: 'wrongChoices' }, 'wrongChoices', /^This dish needs other choices/],
])('a part that stops its combo is named: %j', async (part, problem, text) => {
  menu = { ...menu, items: [meal] };
  answer = (cart) =>
    quote(
      cart,
      { canBePlaced: false },
      { name: 'Burger meal', options: [], parts: [partOf([], part)], problem },
    );
  open('/chicago/cart', [line('m1', 'Burger meal', ['burger'], 1, 1600)]);

  expect(await screen.findByText(text, {}, wait)).toBeVisible();
});
