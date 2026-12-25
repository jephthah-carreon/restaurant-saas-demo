import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { austin, chicago, open, owner, problem, serve } from '../../test/serve';

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const manager = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    displayName: 'Diego Ramirez',
    permissions: ['menus.read', 'menus.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  }),
  'GET /api/backoffice/menu': Response.json({
    currency: 'USD',
    canChange: false,
    readOnlyReason: 'The menu covers every store, and you work in only some of them.',
    textLocked: false,
    canUploadPhotos: true,
    taxCategories: [],
    categories: [],
    items: [],
    modifierGroups: [],
    limits: { categories: 10, items: 50, modifierGroups: 30, optionsPerGroup: 30 },
  }),
};
const allStores = {
  ...manager,
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['menus.read', 'menus.write'],
  }),
};
const pathOf = (storeId: string) => `/api/backoffice/stores/${storeId}/menu`;
const path = pathOf(chicago.id);
const usd = (amount: number) => ({ amount, currency: 'USD' });
const burger = {
  menuItemId: 'i1',
  name: 'Burger',
  basePrice: usd(1450),
  price: null as ReturnType<typeof usd> | null,
  isHidden: false,
  sortOrder: 4 as number | null,
  soldOut: null as { until: string | null; setBy: string | null } | null,
  etag: '"i1-0"',
};
const rings = {
  modifierOptionId: 'o1',
  modifierGroupId: 'g1',
  modifierGroupName: 'Choose a side',
  name: 'Onion rings',
  linkedMenuItemId: null as string | null,
  basePriceDelta: usd(200),
  priceDelta: null as ReturnType<typeof usd> | null,
  isHidden: false,
  soldOut: null as { until: string | null; setBy: string | null } | null,
  etag: '"o1-0"',
};
const menu = (extra: Record<string, unknown> = {}, store = chicago) =>
  Response.json({
    storeId: store.id,
    storeName: store.name,
    currency: 'USD',
    canChange: true,
    readOnlyReason: null,
    items: [burger],
    options: [rings],
    lacking: [],
    ...extra,
  });
const row = async (name: string) => {
  const heading = await screen.findByRole('heading', { level: 3, name }, wait);
  return heading.closest('li')!;
};

test('an option that stands for an item says when the store has none of it', async () => {
  const part = (id: string, name: string, linkedMenuItemId: string | null) => ({
    ...rings,
    modifierOptionId: id,
    name,
    linkedMenuItemId,
  });
  serve({
    ...manager,
    [`GET ${path}`]: menu({
      items: [
        burger,
        {
          ...burger,
          menuItemId: 'i2',
          name: 'Chowder',
          soldOut: { until: null, setBy: 'Mia Chen' },
        },
        { ...burger, menuItemId: 'i3', name: 'Pie', isHidden: true },
        { ...burger, menuItemId: 'i4', name: 'Steak' },
      ],
      lacking: [{ menuItemId: 'i4', modifierGroupNames: ['Cooking'] }],
      options: [
        part('o1', 'My burger', 'i1'),
        part('o2', 'A bowl', 'i2'),
        part('o3', 'A slice', 'i3'),
        part('o4', 'A gone dish', 'i9'),
        part('o5', 'A cut', 'i4'),
      ],
    }),
  });
  open('/manage/menu/store');

  expect(within(await row('My burger')).getByText('Stands for Burger')).toBeVisible();
  expect(
    within(await row('A bowl')).getByText('Stands for Chowder, which is sold out'),
  ).toBeVisible();
  expect(
    within(await row('A slice')).getByText('Stands for Pie, which is hidden here'),
  ).toBeVisible();
  expect(
    within(await row('A cut')).getByText(
      'Stands for Steak, which has too little left to choose from',
    ),
  ).toBeVisible();
  expect(
    within(await row('A gone dish')).getByText(
      'Stands for an item that was archived, so it can’t be ordered',
    ),
  ).toBeVisible();
});

test('an item that lacks a choice it needs says that nobody can order it', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: menu({
      lacking: [{ menuItemId: 'i1', modifierGroupNames: ['Choose a drink', 'Choose a side'] }],
    }),
  });
  open('/manage/menu/store');

  expect(
    within(await row('Burger')).getByText(
      'Sold out to customers: too little left to choose from in Choose a drink and Choose a side',
    ),
  ).toBeVisible();
  expect(within(await row('Onion rings')).queryByText(/Sold out to customers/)).toBeNull();
});

test('a one-store manager sees the base price next to the store’s own', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: menu({
      items: [
        { ...burger, price: usd(1595), isHidden: true },
        {
          ...burger,
          menuItemId: 'i2',
          name: 'Chowder',
          soldOut: { until: null, setBy: 'Mia Chen' },
        },
      ],
    }),
  });
  open('/manage/menu/store');

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Menu at Chicago' }, wait),
  ).toBeVisible();
  const own = await row('Burger');
  expect(within(own).getByText('$15.95 here')).toBeVisible();
  expect(within(own).getByText('Base price $14.50')).toBeVisible();
  expect(within(own).getByText('Hidden here')).toBeVisible();
  const shared = await row('Chowder');
  expect(within(shared).getByText('Base price $14.50')).toBeVisible();
  expect(within(shared).queryByText(/ here$/)).toBeNull();
  expect(within(shared).getByText('Sold out, marked by Mia Chen')).toBeVisible();
  expect(
    within(screen.getByRole('region', { name: 'Choose a side' })).getByText('Base price $2.00'),
  ).toBeVisible();
});

test('the menu page links to the store’s menu', async () => {
  const user = userEvent.setup();
  serve({ ...manager, [`GET ${path}`]: menu() });
  open('/manage/menu');

  await user.click(await screen.findByRole('link', { name: 'Store prices and stock' }, wait));

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Menu at Chicago' }, wait),
  ).toBeVisible();
});

test('someone with several stores picks one first', async () => {
  const user = userEvent.setup();
  serve({ ...allStores, [`GET ${path}`]: menu(), [`GET ${pathOf(austin.id)}`]: menu({}, austin) });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Austin' }, wait));

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Menu at Austin' }, wait),
  ).toHaveFocus();
  const switcher = screen.getByLabelText('Store');
  expect(switcher).toHaveValue(austin.id);

  await user.selectOptions(switcher, 'Chicago');

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Menu at Chicago' }, wait),
  ).toBeVisible();
  expect(await screen.findByRole('button', { name: 'Edit Burger' })).toBeVisible();
  expect(switcher).toHaveFocus();
});

test('a store that is still loading keeps the rest of the page', async () => {
  const user = userEvent.setup();
  localStorage.setItem('backoffice.store', chicago.id);
  let answer: (reply: Response) => void = () => undefined;
  serve({
    ...allStores,
    [`GET ${path}`]: menu(),
    [`GET ${pathOf(austin.id)}`]: () => new Promise<Response>((resolve) => (answer = resolve)),
  });
  open('/manage/menu/store');
  await row('Burger');

  await user.selectOptions(screen.getByLabelText('Store'), 'Austin');

  expect(await screen.findByText('Loading…')).toBeVisible();
  expect(screen.getByLabelText('Store')).toHaveFocus();
  answer(menu({}, austin));
  await row('Burger');
});

test('a store that didn’t load can be tried again', async () => {
  const user = userEvent.setup();
  const down = () => Promise.reject(new TypeError('offline'));
  serve({ ...manager, [`GET ${path}`]: [down, down, menu()] });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Try again' }, wait));

  expect(await row('Burger')).toBeVisible();
  expect(screen.getByRole('heading', { level: 1, name: 'Menu at Chicago' })).toHaveFocus();
});

test('a store that is no longer theirs says so, and their stores are read again', async () => {
  const user = userEvent.setup();
  const both = {
    ...owner,
    permissions: ['menus.read'],
    stores: { allStores: false, storeIds: [], open: [austin, chicago] },
  };
  localStorage.setItem('backoffice.store', chicago.id);
  serve({
    ...manager,
    'GET /api/backoffice/me': [
      Response.json(both),
      Response.json({ ...both, stores: { ...both.stores, open: [austin] } }),
    ],
    [`GET ${path}`]: problem(404, 'request.not_found'),
    [`GET /api/backoffice/stores/${austin.id}/menu`]: menu({
      storeId: austin.id,
      storeName: 'Austin',
    }),
  });
  open('/manage/menu/store');

  expect(await screen.findByText(/no longer one of yours/, {}, wait)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Show my stores' }));

  expect(await screen.findByRole('heading', { level: 1, name: 'Menu at Austin' })).toHaveFocus();
});

test('a permission taken away meanwhile is named', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: problem(403, 'permission.denied', { permission: 'menus.read' }),
  });
  open('/manage/menu/store');

  expect(
    await screen.findByRole('heading', { name: "You don't have access to this page" }, wait),
  ).toBeVisible();
  expect(screen.getByText('menus.read')).toBeVisible();
});

test('a refused return to stock keeps its button and says why', async () => {
  const user = userEvent.setup();
  serve({
    ...manager,
    [`GET ${path}`]: menu({ items: [{ ...burger, soldOut: { until: null, setBy: null } }] }),
    [`DELETE ${path}/items/i1/sold-out`]: () => Promise.reject(new TypeError('offline')),
  });
  open('/manage/menu/store');

  const button = await screen.findByRole('button', { name: 'Put Burger back in stock' }, wait);
  await user.click(button);

  expect(await screen.findByRole('alert')).toBeVisible();
  expect(button).toHaveFocus();
});

test('a sold-out mark leaves the page when its time is up', async () => {
  const soldOut = { until: new Date(Date.now() + 1_500).toISOString(), setBy: null };
  serve({ ...manager, [`GET ${path}`]: [menu({ items: [{ ...burger, soldOut }] }), menu()] });
  open('/manage/menu/store');

  expect(within(await row('Burger')).getByText(/^Sold out until/)).toHaveTextContent(
    new Date().toLocaleTimeString(undefined, { timeZoneName: 'short' }).split(' ').at(-1)!,
  );

  await waitFor(() => expect(screen.queryByText(/^Sold out until/)).toBeNull(), wait);
});

test('a store price is set, and cleared by emptying it, under its version', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const priced = { ...burger, price: usd(1595), isHidden: true, etag: '"i1-1"' };
  const sent = serve({
    ...manager,
    [`GET ${path}`]: [menu(), menu({ items: [priced] }), menu()],
    [`PUT ${path}/items/i1`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return Response.json(ifMatch.length === 1 ? priced : burger);
    },
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  let dialog = await screen.findByRole('dialog', { name: 'Burger at Chicago' });
  expect(within(dialog).getByText('Leave empty to use the base price, $14.50.')).toBeVisible();
  await user.type(within(dialog).getByLabelText('Price here (USD)'), '15.95');
  await user.click(within(dialog).getByLabelText('Hide it at this store'));
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(within(await row('Burger')).getByText('$15.95 here')).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Edit Burger' }));
  dialog = await screen.findByRole('dialog', { name: 'Burger at Chicago' });
  expect(within(dialog).getByLabelText('Price here (USD)')).toHaveValue('15.95');
  await user.clear(within(dialog).getByLabelText('Price here (USD)'));
  await user.click(within(dialog).getByLabelText('Hide it at this store'));
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByText('$15.95 here')).toBeNull());

  expect(ifMatch).toEqual(['"i1-0"', '"i1-1"']);
  expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toEqual([
    { price: usd(1595), isHidden: true, sortOrder: 4 },
    { price: null, isHidden: false, sortOrder: 4 },
  ]);
});

test('an option’s price here can be nothing', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/options/o1`]: Response.json(rings),
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Edit Onion rings' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Onion rings at Chicago' });
  await user.type(within(dialog).getByLabelText('Adds here (USD)'), '0');
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Onion rings saved.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    priceDelta: usd(0),
    isHidden: false,
  });
});

test('a wrong price and a refusal show on the price', async () => {
  const user = userEvent.setup();
  serve({
    ...manager,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: problem(400, 'request.invalid', {
      errors: { Price: ['Enter a price from 0 to 10000.'] },
    }),
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  const price = within(dialog).getByLabelText('Price here (USD)');
  await user.type(price, 'free');
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));
  expect(await within(dialog).findByText(/such as 12\.50/)).toBeVisible();
  await user.clear(price);
  await user.type(price, '12');
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));

  expect(await within(dialog).findByText('Enter a price from 0 to 10000.')).toBeVisible();
});

test('something someone else changed offers a reload', async () => {
  const user = userEvent.setup();
  serve({
    ...manager,
    [`GET ${path}`]: [menu(), menu({ items: [{ ...burger, price: usd(1700), etag: '"i1-9"' }] })],
    [`PUT ${path}/items/i1`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  await waitFor(() =>
    expect(within(dialog).getByLabelText('Price here (USD)')).toHaveValue('17.00'),
  );
});

test('an item is marked sold out for a while and put back in stock', async () => {
  const user = userEvent.setup();
  const until = new Date(Date.now() + 4 * 3_600_000).toISOString();
  const soldOut = { until, setBy: 'Diego Ramirez' };
  const sent = serve({
    ...manager,
    [`GET ${path}`]: [menu(), menu({ items: [{ ...burger, soldOut }] }), menu()],
    [`PUT ${path}/items/i1/sold-out`]: Response.json(soldOut),
    [`DELETE ${path}/items/i1/sold-out`]: new Response(null, { status: 204 }),
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Mark Burger sold out' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Burger is sold out' });
  await user.selectOptions(within(dialog).getByLabelText('For how long'), 'For 4 hours');
  const before = Date.now();
  await user.click(within(dialog).getByRole('button', { name: 'Mark sold out' }));

  expect(await screen.findByText('Burger marked sold out.')).toHaveFocus();
  expect(
    within(await row('Burger')).getByText(/^Sold out until .+, marked by Diego/),
  ).toBeVisible();
  const body = sent.find(({ method }) => method === 'PUT')?.body as { until: string };
  expect(Math.abs(Date.parse(body.until) - before - 4 * 3_600_000)).toBeLessThan(60_000);

  await user.click(screen.getByRole('button', { name: 'Put Burger back in stock' }));
  expect(await screen.findByText('Burger is back in stock.')).toHaveFocus();
  expect(screen.getByRole('button', { name: 'Mark Burger sold out' })).toBeVisible();
});

test('an option is sold out until someone says otherwise', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/options/o1/sold-out`]: Response.json({ until: null, setBy: 'Diego Ramirez' }),
  });
  open('/manage/menu/store');

  await user.click(await screen.findByRole('button', { name: 'Mark Onion rings sold out' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Onion rings is sold out' });
  await user.click(within(dialog).getByRole('button', { name: 'Mark sold out' }));

  expect(await screen.findByText('Onion rings marked sold out.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({ until: null });
});

test('someone who can only look gets no buttons', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: menu({ canChange: false, readOnlyReason: "Your role can't change the menu." }),
  });
  open('/manage/menu/store');

  expect(await screen.findByText("Your role can't change the menu.", {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Edit|Mark|Put)/ })).toBeNull();
});
