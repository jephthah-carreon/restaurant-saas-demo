import { onlineManager } from '@tanstack/react-query';
import { cleanup, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const me = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['menus.read', 'menus.write'],
  }),
};
const path = '/api/backoffice/menu';
const usd = (amount: number) => ({ amount, currency: 'USD' });
const item = (id: string, name: string, categoryIds: string[], extra = {}) => ({
  id,
  kind: 'standard',
  name,
  description: null as string | null,
  basePrice: usd(1450),
  taxCategoryId: 't-food',
  dietaryTags: [],
  categoryIds,
  modifierGroups: [{ modifierGroupId: 'g1', minSelections: null, maxSelections: 2 }],
  image: {
    id: 'p1',
    presetKey: null,
    small: { url: 'https://media.test/p1-400.webp', width: 400, height: 300 },
    large: { url: 'https://media.test/p1-1600.webp', width: 1600, height: 1200 },
  },
  mealUpgradeComboId: null as string | null,
  etag: `"${id}-1"`,
  ...extra,
});
const burger = item('i1', 'Burger', ['c1'], {
  description: 'Two patties.',
  dietaryTags: ['spicy'],
});
const soup = item('i2', 'Soup', ['c1', 'c2'], { basePrice: usd(700) });
const pie = item('i3', 'Pie', []);
const category = (id: string, name: string, itemIds: string[]) => ({
  id,
  name,
  itemIds,
  etag: `"${id}-1"`,
  itemOrderEtag: `"${id}-items-${itemIds.join()}"`,
});
const mains = category('c1', 'Mains', ['i1', 'i2']);
const starters = category('c2', 'Starters', ['i2']);
const menu = (extra: Record<string, unknown> = {}) =>
  Response.json({
    currency: 'USD',
    canChange: true,
    readOnlyReason: null,
    textLocked: false,
    canUploadPhotos: true,
    taxCategories: [
      { id: 't-food', kind: 'preparedFood', name: 'Prepared food' },
      { id: 't-drink', kind: 'softDrink', name: 'Soft drinks' },
    ],
    categories: [mains, starters],
    categoryOrderEtag: '"order-1"',
    items: [burger, pie, soup],
    modifierGroups: [],
    presetImages: [
      { key: 'burger', name: 'Burger', url: 'https://media.test/burger.svg' },
      { key: 'pie', name: 'Pie', url: 'https://media.test/pie.svg' },
    ],
    limits: { categories: 10, items: 50, modifierGroups: 30, optionsPerGroup: 30 },
    ...extra,
  });
const dish = (key: string, name: string, price: number, onMenu = false) => ({
  key,
  name,
  description: `${name} as it comes.`,
  suggestedPrice: usd(price),
  taxCategoryId: 't-food',
  dietaryTags: ['vegan'],
  imageKey: 'pie',
  onMenu,
});
const section = (name: string) => screen.findByRole('region', { name }, wait);
const rowNames = (region: HTMLElement) =>
  within(region)
    .getAllByRole('heading', { level: 3 })
    .map((heading) => heading.textContent);

test('the menu shows each category in order with its items, and the items in none', async () => {
  serve({ ...me, [`GET ${path}`]: menu() });
  open('/manage/menu');

  const first = await section('Mains');
  expect(rowNames(first)).toEqual(['Burger', 'Soup']);
  expect(within(first).getByText('$14.50')).toBeVisible();
  expect(within(first).getByText('Two patties.')).toBeVisible();
  expect(within(first).getByText('Spicy')).toBeVisible();
  expect(rowNames(await section('Starters'))).toEqual(['Soup']);
  expect(rowNames(await section('Not in a category'))).toEqual(['Pie']);
  expect(screen.getByRole('link', { name: 'Menu' })).toHaveAttribute('aria-current', 'page');
});

test('a slow menu says it is loading, opened directly and from another page', async () => {
  const user = userEvent.setup();
  let answer = () => {};
  const slow = () => new Promise<Response>((resolve) => (answer = () => resolve(menu())));
  serve({ ...me, [`GET ${path}`]: slow });
  open('/manage/menu');

  expect(await screen.findByText('Loading…', undefined, wait)).toHaveRole('status');
  answer();
  expect(await section('Mains')).toBeVisible();
  expect(screen.queryByText('Loading…')).not.toBeInTheDocument();
  cleanup();

  open('/manage/');
  await user.click(await screen.findByRole('link', { name: 'Menu' }, wait));
  expect(await screen.findByText('Loading…', undefined, wait)).toHaveRole('status');
  expect(screen.getByRole('link', { name: 'Menu' })).toBeVisible();
  answer();
  expect(await section('Mains')).toBeVisible();
});

test('an empty menu says so and takes its first category', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      menu({ categories: [], items: [] }),
      menu({ categories: [category('c1', 'Mains', [])], items: [] }),
    ],
    [`POST ${path}/categories`]: Response.json(category('c1', 'Mains', []), { status: 201 }),
  });
  open('/manage/menu');

  expect(await screen.findByText(/The menu is empty/, {}, wait)).toBeVisible();
  await user.type(screen.getByLabelText('Category name'), ' Mains ');
  await user.click(screen.getByRole('button', { name: 'Add category' }));

  expect(await screen.findByText('Mains added.')).toHaveFocus();
  expect(within(await section('Mains')).getByText('No items yet.')).toBeVisible();
  expect(screen.getByLabelText('Category name')).toHaveValue('');
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({ name: 'Mains' });
});

test('a price edit sends the whole item with its version and keeps its modifier groups and photo', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [{ ...burger, basePrice: usd(1525) }, pie, soup] })],
    [`PUT ${path}/items/i1`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return Response.json({ ...burger, basePrice: usd(1525) });
    },
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Edit Burger' });
  const price = within(dialog).getByLabelText('Price (USD)');
  expect(price).toHaveValue('14.50');
  await user.clear(price);
  await user.type(price, '15.25');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(within(await section('Mains')).getByText('$15.25')).toBeVisible();
  expect(ifMatch).toEqual(['"i1-1"']);
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    kind: 'standard',
    name: 'Burger',
    description: 'Two patties.',
    basePrice: usd(1525),
    taxCategoryId: 't-food',
    dietaryTags: ['spicy'],
    categoryIds: ['c1'],
    modifierGroups: burger.modifierGroups,
    imageId: 'p1',
    presetImageKey: null,
    mealUpgradeComboId: null,
  });
});

test('adding an item sends the chosen categories, tags and tax', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`POST ${path}/items`]: Response.json(item('i4', 'Cola', ['c2']), { status: 201 }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add an item' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Add an item' });
  await user.click(within(dialog).getByRole('button', { name: 'Add item' }));
  expect(await within(dialog).findByText('Enter a name.')).toBeVisible();
  expect(within(dialog).getByText('Enter a price from 0 to 10000, such as 12.50.')).toBeVisible();

  await user.type(within(dialog).getByLabelText('Name'), 'Cola');
  await user.type(within(dialog).getByLabelText('Price (USD)'), '2.75');
  await user.selectOptions(within(dialog).getByLabelText('Tax category'), 'Soft drinks');
  await user.click(within(dialog).getByLabelText('Starters'));
  await user.click(within(dialog).getByLabelText('Vegan'));
  await user.click(within(dialog).getByRole('button', { name: 'Add item' }));

  expect(await screen.findByText('Cola added.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    kind: 'standard',
    name: 'Cola',
    description: null,
    basePrice: usd(275),
    taxCategoryId: 't-drink',
    dietaryTags: ['vegan'],
    categoryIds: ['c2'],
    modifierGroups: [],
    imageId: null,
    presetImageKey: null,
    mealUpgradeComboId: null,
  });
});

test('an item someone else changed offers a reload, then saves with the new version', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const fresh = { ...burger, name: 'Big burger', etag: '"i1-2"' };
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [fresh, pie, soup] })],
    [`PUT ${path}/items/i1`]: [
      (request: Request) => {
        ifMatch.push(request.headers.get('If-Match'));
        return problem(412, 'request.precondition_failed');
      },
      (request: Request) => {
        ifMatch.push(request.headers.get('If-Match'));
        return Response.json(fresh);
      },
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  expect(
    await within(dialog).findByText(
      /Someone changed this item, one of its groups or its meal since you opened it/,
    ),
  ).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Reload' })).toHaveFocus();

  await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
  await waitFor(() => expect(within(dialog).getByLabelText('Name')).toHaveValue('Big burger'));
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Big burger saved.')).toHaveFocus();
  expect(ifMatch).toEqual(['"i1-1"', '"i1-2"']);
});

test('reloading an item that was archived says so', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [pie, soup] })],
    [`PUT ${path}/items/i1`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  expect(await within(dialog).findByText(/no longer on the menu/)).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Save item' })).toBeDisabled();
});

test('only a combo is offered a group made of menu items', async () => {
  const user = userEvent.setup();
  const group = (id: string, name: string, linkedMenuItemId: string | null) => ({
    id,
    name,
    kitchenName: null,
    minSelections: 0,
    maxSelections: null,
    freeSelections: 0,
    options: [
      {
        id: `${id}-o`,
        name,
        priceDelta: usd(0),
        taxCategoryId: null,
        linkedMenuItemId,
        isDefault: false,
      },
    ],
    etag: `"${id}-1"`,
  });
  serve({
    ...me,
    [`GET ${path}`]: menu({
      items: [pie, item('i4', 'Meal', [], { kind: 'combo', modifierGroups: [] })],
      categories: [],
      modifierGroups: [group('g8', 'Extras', null), group('g9', 'Main', 'i1')],
    }),
  });
  open('/manage/menu');

  const offered = async (name: string) => {
    await user.click(await screen.findByRole('button', { name: `Edit ${name}` }, wait));
    const dialog = await screen.findByRole('dialog', { name: `Edit ${name}` });
    const options = within(within(dialog).getByLabelText('Add a modifier group')).getAllByRole(
      'option',
    );
    await user.keyboard('{Escape}');
    return options.map((option) => option.textContent);
  };
  expect(await offered('Pie')).toEqual(['Extras']);
  expect(await offered('Meal')).toEqual(['Extras', 'Main']);
});

test('a group made of menu items meanwhile is named where it is refused', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu({
      items: [
        item('i1', 'Burger', [], {
          modifierGroups: [{ modifierGroupId: 'g1', minSelections: null, maxSelections: null }],
        }),
      ],
      categories: [],
      modifierGroups: [
        {
          id: 'g1',
          name: 'Choose a side',
          kitchenName: null,
          minSelections: 0,
          maxSelections: null,
          freeSelections: 0,
          options: [],
        },
      ],
    }),
    [`PUT ${path}/items/i1`]: problem(400, 'request.invalid', {
      errors: {
        BasePrice: ['Enter the price in USD.'],
        'ModifierGroups[0]': ['This group is made of menu items, so only a combo can have it.'],
      },
    }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  const group = (await within(dialog).findByText(/only a combo can have it/)).closest('fieldset')!;
  expect(within(group).getByText('Choose a side')).toBeVisible();
});

test('a combo is added as one and is marked on the menu', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({
      items: [pie, item('i4', 'Meal', [], { kind: 'combo', modifierGroups: [] })],
      categories: [],
      modifierGroups: [
        {
          id: 'g1',
          name: 'Extras',
          kitchenName: null,
          minSelections: 0,
          maxSelections: null,
          freeSelections: 0,
          options: [],
        },
      ],
    }),
    [`POST ${path}/items`]: Response.json(item('i5', 'Set', [], { kind: 'combo' }), {
      status: 201,
    }),
  });
  open('/manage/menu');

  const meal = (await screen.findByRole('heading', { level: 3, name: 'Meal' }, wait)).closest(
    'li',
  )!;
  expect(within(meal).getByText('Combo')).toBeVisible();
  const other = screen.getByRole('heading', { level: 3, name: 'Pie' }).closest('li')!;
  expect(within(other).queryByText('Combo')).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Add a combo' }));
  const dialog = await screen.findByRole('dialog', { name: 'Add a combo' });
  expect(within(dialog).getByText(/Make a modifier group of menu items first/)).toBeVisible();
  await user.type(within(dialog).getByLabelText('Name'), 'Set');
  await user.type(within(dialog).getByLabelText('Price (USD)'), '15');
  await user.click(within(dialog).getByRole('button', { name: 'Add to combo' }));
  await user.click(within(dialog).getByRole('button', { name: 'Add combo' }));

  expect(await screen.findByText('Set added.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'POST')?.body).toMatchObject({
    kind: 'combo',
    name: 'Set',
    modifierGroups: [{ modifierGroupId: 'g1' }],
  });
});

const madeOf = (id: string, ...itemIds: string[]) => ({
  id,
  name: `Group ${id}`,
  kitchenName: null,
  minSelections: 1,
  maxSelections: 1,
  freeSelections: 0,
  options: itemIds.map((linkedMenuItemId) => ({
    id: `${id}-${linkedMenuItemId}`,
    name: linkedMenuItemId,
    priceDelta: usd(0),
    taxCategoryId: null,
    linkedMenuItemId,
    isDefault: false,
  })),
  etag: `"${id}-1"`,
});
const comboOf = (id: string, name: string, groupId: string) =>
  item(id, name, [], {
    kind: 'combo',
    modifierGroups: [{ modifierGroupId: groupId, minSelections: null, maxSelections: null }],
  });

test('an item is offered as one of the meals it is in', async () => {
  const user = userEvent.setup();
  const items = [burger, soup, comboOf('m1', 'Burger meal', 'g1'), comboOf('m2', 'Soup set', 'g2')];
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ items, modifierGroups: [madeOf('g1', 'i1'), madeOf('g2', 'i2')] }),
    [`PUT ${path}/items/i1`]: Response.json({ ...burger, mealUpgradeComboId: 'm1' }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  const meal = within(dialog).getByLabelText('Offer as a meal');
  expect(
    within(meal)
      .getAllByRole('option')
      .map(({ textContent }) => textContent),
  ).toEqual(['No meal', 'Burger meal']);
  await user.selectOptions(meal, 'Burger meal');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'PUT')?.body).toMatchObject({
    mealUpgradeComboId: 'm1',
  });
});

test('a meal the item was taken out of is no longer chosen', async () => {
  const user = userEvent.setup();
  const items = [
    { ...burger, mealUpgradeComboId: 'm2' },
    comboOf('m1', 'Burger meal', 'g1'),
    comboOf('m2', 'Soup set', 'g2'),
  ];
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ items, modifierGroups: [madeOf('g1', 'i1'), madeOf('g2', 'i2')] }),
    [`PUT ${path}/items/i1`]: Response.json(burger),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  expect(within(dialog).getByLabelText('Offer as a meal')).toHaveValue('');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'PUT')?.body).toMatchObject({
    mealUpgradeComboId: null,
  });
});

test('a meal that loses the item while the form is open is dropped by reloading', async () => {
  const user = userEvent.setup();
  const items = [{ ...burger, mealUpgradeComboId: 'm1' }, comboOf('m1', 'Burger meal', 'g1')];
  const bodies: unknown[] = [];
  serve({
    ...me,
    [`GET ${path}`]: [
      menu({ items, modifierGroups: [madeOf('g1', 'i1')] }),
      menu({ items, modifierGroups: [madeOf('g1', 'i2')] }),
    ],
    [`PUT ${path}/items/i1`]: async (request: Request) => {
      bodies.push(await request.json());
      return bodies.length === 1
        ? problem(400, 'request.invalid', {
            errors: { MealUpgradeComboId: ['Choose a combo that has this item.'] },
          })
        : Response.json(burger);
    },
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));
  await waitFor(() => expect(within(dialog).queryByLabelText('Offer as a meal')).toBeNull());
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(bodies).toMatchObject([{ mealUpgradeComboId: 'm1' }, { mealUpgradeComboId: null }]);
});

test('only an item that is in a combo can be offered as a meal', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu({
      items: [burger, soup, comboOf('m2', 'Soup set', 'g2')],
      modifierGroups: [madeOf('g2', 'i2')],
    }),
  });
  open('/manage/menu');

  for (const name of ['Burger', 'Soup set']) {
    await user.click(await screen.findByRole('button', { name: `Edit ${name}` }, wait));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).queryByLabelText('Offer as a meal')).toBeNull();
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
  }
});

test('a refusal shows on its field', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: problem(400, 'request.invalid', {
      errors: { BasePrice: ['Enter the price in USD.'] },
    }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await within(dialog).findByText('Enter the price in USD.')).toBeVisible();
  expect(within(dialog).getByLabelText('Price (USD)')).toHaveFocus();
});

test('moving an item keeps focus on its button and sends the whole order', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      menu(),
      menu({ categories: [category('c1', 'Mains', ['i2', 'i1']), starters] }),
    ],
    [`PUT ${path}/categories/c1/item-order`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return new Response(null, { status: 204 });
    },
  });
  open('/manage/menu');

  const down = await screen.findByRole('button', { name: 'Move Burger down in Mains' }, wait);
  await user.click(down);

  await waitFor(async () => expect(rowNames(await section('Mains'))).toEqual(['Soup', 'Burger']));
  expect(screen.getByText('Burger is now 2 of 2 in Mains.')).toBeVisible();
  expect(screen.getByRole('button', { name: 'Move Burger down in Mains' })).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({ itemIds: ['i2', 'i1'] });
  expect(ifMatch).toEqual(['"c1-items-i1,i2"']);
});

test('moving a category sends the whole order', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ categories: [starters, mains] })],
    [`PUT ${path}/category-order`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return new Response(null, { status: 204 });
    },
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Move Starters up' }, wait));

  expect(await screen.findByText('Starters is now 1 of 2.')).toBeVisible();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({ categoryIds: ['c2', 'c1'] });
  expect(ifMatch).toEqual(['"order-1"']);
});

test('a move from an old order says so and shows the newer one', async () => {
  const user = userEvent.setup();
  const detail = 'The category order changed since you opened it. Reload the menu and try again.';
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ categories: [starters, mains] })],
    [`PUT ${path}/category-order`]: Response.json(
      { status: 412, code: 'request.precondition_failed', detail },
      { status: 412 },
    ),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Move Starters up' }, wait));

  expect(await screen.findByText(detail)).toBeVisible();
  await waitFor(() =>
    expect(screen.getByRole('button', { name: 'Move Starters up' })).toHaveAttribute(
      'aria-disabled',
      'true',
    ),
  );
  expect(screen.queryByText('Starters is now 1 of 2.')).not.toBeInTheDocument();
});

test('renaming and archiving a category send its version', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const renamed = { ...starters, name: 'Small plates', etag: '"c2-2"' };
  serve({
    ...me,
    [`GET ${path}`]: [
      menu(),
      menu({ categories: [mains, renamed] }),
      menu({ categories: [mains] }),
    ],
    [`PUT ${path}/categories/c2`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return Response.json(renamed);
    },
    [`DELETE ${path}/categories/c2`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return new Response(null, { status: 204 });
    },
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Rename Starters' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Rename Starters' });
  await user.clear(within(dialog).getByLabelText('Category name'));
  await user.type(within(dialog).getByLabelText('Category name'), 'Small plates');
  await user.click(within(dialog).getByRole('button', { name: 'Save name' }));
  expect(await screen.findByText('Small plates saved.')).toHaveFocus();

  await user.click(await screen.findByRole('button', { name: 'Archive Small plates' }));
  await user.click(await screen.findByRole('button', { name: 'Archive category' }));
  expect(await screen.findByText('Small plates archived.')).toHaveFocus();
  expect(screen.queryByRole('region', { name: 'Small plates' })).toBeNull();
  expect(ifMatch).toEqual(['"c2-1"', '"c2-2"']);
});

test('a shared demo restaurant offers no button that takes its combos apart', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu({
      textLocked: true,
      items: [burger, pie, comboOf('m1', 'Burger meal', 'g1')],
      modifierGroups: [madeOf('g1', 'i1')],
    }),
  });
  open('/manage/menu');

  expect(await screen.findByRole('button', { name: 'Archive Pie' }, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Archive Burger' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Archive Burger meal' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Edit Burger meal' }));
  const dialog = await screen.findByRole('dialog', { name: 'Edit Burger meal' });
  expect(within(dialog).getAllByLabelText('Choose at least')).toHaveLength(1);
  expect(within(dialog).queryByRole('button', { name: /^Remove / })).toBeNull();
});

test('archiving an item names the combos it is a choice in', async () => {
  const user = userEvent.setup();
  const items = [burger, soup, comboOf('m1', 'Burger meal', 'g1'), comboOf('m2', 'Soup set', 'g2')];
  serve({
    ...me,
    [`GET ${path}`]: menu({ items, modifierGroups: [madeOf('g1', 'i1'), madeOf('g2', 'i2')] }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Archive Burger' }, wait));
  expect(
    await screen.findByRole('dialog', { name: 'Archive Burger?' }),
  ).toHaveAccessibleDescription(
    /It is no longer a choice in Burger meal\. A combo can’t be ordered while a choice it needs has nothing left\./,
  );
  await user.click(screen.getByRole('button', { name: 'Cancel' }));
  await user.click(screen.getByRole('button', { name: 'Archive Burger meal' }));
  expect(
    await screen.findByRole('dialog', { name: 'Archive Burger meal?' }),
  ).not.toHaveAccessibleDescription(/no longer a choice/);
});

test('an archive refused because the item changed says why and reloads the menu', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`DELETE ${path}/items/i3`]: problem(412, 'request.precondition_failed', {
      detail: 'The item changed since you opened it. Reload the menu and try again.',
    }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Archive Pie' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Archive item' }));

  expect(await screen.findByRole('alert')).toHaveTextContent('The item changed');
  await waitFor(() =>
    expect(sent.filter((call) => call.method === 'GET' && call.path === path)).toHaveLength(2),
  );
});

test('a shared demo restaurant keeps its text and adds preset dishes', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ textLocked: true }),
    [`GET ${path}/preset-dishes`]: Response.json([
      dish('soup', 'Tomato soup', 800, true),
      dish('tacos', 'Fish tacos', 1550),
      dish('pie', 'Apple pie', 800),
    ]),
    [`POST ${path}/items/from-preset`]: Response.json(item('i5', 'Apple pie', ['c1']), {
      status: 201,
    }),
  });
  open('/manage/menu');

  expect(
    await screen.findByText(/names and descriptions stay as they are/, {}, wait),
  ).toBeVisible();
  expect(screen.queryByLabelText('Category name')).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add an item' })).toBeNull();
  expect(screen.queryByRole('button', { name: /^Rename / })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Archive Mains' })).toBeNull();
  expect(screen.getByRole('button', { name: 'Archive Pie' })).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Edit Burger' }));
  const edit = await screen.findByRole('dialog', { name: 'Edit Burger' });
  expect(within(edit).getByLabelText('Name')).toHaveAttribute('readonly');
  expect(within(edit).getByLabelText('Description')).toHaveAttribute('readonly');
  await user.click(within(edit).getByRole('button', { name: 'Cancel' }));

  await user.click(screen.getByRole('button', { name: 'Add a preset dish' }));
  const add = await screen.findByRole('dialog', { name: 'Add a preset dish' });
  const choice = await within(add).findByLabelText('Dish');
  expect(within(choice).queryByRole('option', { name: 'Tomato soup' })).toBeNull();
  expect(within(add).getByLabelText('Price (USD)')).toHaveValue('15.50');
  await user.selectOptions(choice, 'Apple pie');
  expect(within(add).getByText('Apple pie as it comes.')).toBeVisible();
  expect(add.querySelector('img')).toHaveAttribute('src', 'https://media.test/pie.svg');
  expect(within(add).getByLabelText('Price (USD)')).toHaveValue('8.00');
  await user.click(within(add).getByLabelText('Mains'));
  await user.click(within(add).getByRole('button', { name: 'Add dish' }));

  expect(await screen.findByText('Apple pie added.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    presetKey: 'pie',
    basePrice: usd(800),
    categoryIds: ['c1'],
  });
});

test('preset dishes that fail to load can be tried again', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`GET ${path}/preset-dishes`]: [
      problem(403, 'permission.denied'),
      Response.json([dish('tacos', 'Fish tacos', 1550)]),
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add a preset dish' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Try again' }, wait));

  expect(await screen.findByLabelText('Dish')).toHaveDisplayValue('Fish tacos');
});

const shown = (region: HTMLElement) => region.querySelector('img')?.getAttribute('src');

async function editBurger(user: ReturnType<typeof userEvent.setup>) {
  open('/manage/menu');
  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  return screen.findByRole('dialog', { name: 'Edit Burger' });
}

test('items show their image, or a placeholder without one', async () => {
  serve({ ...me, [`GET ${path}`]: menu({ items: [burger, { ...pie, image: null }, soup] }) });
  open('/manage/menu');

  expect(shown(await section('Mains'))).toBe('https://media.test/p1-400.webp');
  const loose = await section('Not in a category');
  expect(shown(loose)).toBeUndefined();
  expect(loose.querySelector('li svg')).not.toBeNull();
});

test.each([
  ['a shared demo restaurant', true],
  ["a visitor's own restaurant", false],
])('%s swaps a photo for a preset image, and gets no upload', async (_, textLocked) => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ textLocked, canUploadPhotos: false }),
    [`PUT ${path}/items/i1`]: Response.json(burger),
  });
  const dialog = await editBurger(user);
  const image = within(dialog).getByLabelText('Image');

  expect(within(dialog).queryByLabelText('Upload a photo')).toBeNull();
  expect(image).toHaveDisplayValue('Uploaded photo');
  await user.selectOptions(image, 'Pie');
  expect(shown(dialog)).toBe('https://media.test/pie.svg');
  await user.selectOptions(image, 'Uploaded photo');
  expect(shown(dialog)).toBe('https://media.test/p1-400.webp');
  await user.selectOptions(image, 'No image');
  expect(shown(dialog)).toBeUndefined();
  await user.selectOptions(image, 'Burger');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
    imageId: null,
    presetImageKey: 'burger',
  });
});

test('an uploaded photo shows at once and is saved with the item', async () => {
  const user = userEvent.setup();
  const types: (string | null)[] = [];
  let finish: (reply: Response) => void = () => undefined;
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`POST ${path}/images`]: (request: Request) => {
      types.push(request.headers.get('Content-Type'));
      return new Promise<Response>((resolve) => (finish = resolve));
    },
    [`PUT ${path}/items/i1`]: Response.json(burger),
  });
  const dialog = await editBurger(user);
  await user.upload(
    within(dialog).getByLabelText('Upload a photo'),
    new File(['photo'], 'burger.jpg', { type: 'image/jpeg' }),
  );

  expect(await within(dialog).findByText('Uploading…')).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Save item' })).toBeDisabled();
  finish(
    Response.json(
      {
        ...burger.image,
        id: 'p2',
        small: { url: 'https://media.test/p2-400.webp', width: 400, height: 300 },
      },
      { status: 201 },
    ),
  );

  expect(await within(dialog).findByText('Photo uploaded. Save the item to use it.')).toBeVisible();
  expect(shown(dialog)).toBe('https://media.test/p2-400.webp');
  expect(types).toEqual(['application/octet-stream']);
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
    imageId: 'p2',
    presetImageKey: null,
  });
});

test('a photo that is too large or refused says why and keeps the old one', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`POST ${path}/images`]: problem(400, 'validation_failed', {
      errors: { file: ['This photo is damaged. Choose another.'] },
    }),
  });
  const dialog = await editBurger(user);
  const upload = within(dialog).getByLabelText('Upload a photo');

  await user.upload(
    upload,
    new File([new Uint8Array(5 * 1024 * 1024 + 1)], 'big.jpg', { type: 'image/jpeg' }),
  );
  expect(await within(dialog).findByText('Choose a photo of up to 5 MB.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'POST')).toBe(false);

  await user.upload(upload, new File(['x'], 'damaged.jpg', { type: 'image/jpeg' }));
  expect(await within(dialog).findByRole('alert')).toHaveTextContent(
    'This photo is damaged. Choose another.',
  );
  expect(upload).toHaveAttribute('aria-invalid', 'true');
  expect(shown(dialog)).toBe('https://media.test/p1-400.webp');
  expect(within(dialog).getByRole('button', { name: 'Save item' })).toBeEnabled();
});

test('an image chosen from the list waits for a running upload', async () => {
  const user = userEvent.setup();
  let finish: (reply: Response) => void = () => undefined;
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`POST ${path}/images`]: () => new Promise<Response>((resolve) => (finish = resolve)),
  });
  const dialog = await editBurger(user);
  const upload = within(dialog).getByLabelText('Upload a photo');

  await user.upload(upload, new File(['photo'], 'burger.jpg', { type: 'image/jpeg' }));

  expect(await within(dialog).findByText('Uploading…')).toBeVisible();
  expect(within(dialog).getByLabelText('Image')).toBeDisabled();
  expect(upload).toHaveFocus();
  finish(Response.json({ ...burger.image, id: 'p2' }, { status: 201 }));
  expect(await within(dialog).findByText('Photo uploaded. Save the item to use it.')).toBeVisible();
  expect(within(dialog).getByLabelText('Image')).toBeEnabled();
  expect(upload).toHaveFocus();
});

test('reloading a changed item shows its image and keeps the uploaded photo to choose', async () => {
  const user = userEvent.setup();
  const fresh = {
    ...burger,
    image: {
      id: null,
      presetKey: 'pie',
      small: { url: 'https://media.test/pie.svg', width: 1200, height: 900 },
      large: { url: 'https://media.test/pie.svg', width: 1200, height: 900 },
    },
    etag: '"i1-2"',
  };
  const sent = serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [fresh, pie, soup] })],
    [`POST ${path}/images`]: Response.json(
      {
        ...burger.image,
        id: 'p2',
        small: { url: 'https://media.test/p2-400.webp', width: 400, height: 300 },
      },
      { status: 201 },
    ),
    [`PUT ${path}/items/i1`]: [problem(412, 'request.precondition_failed'), Response.json(fresh)],
  });
  const dialog = await editBurger(user);
  await user.upload(
    within(dialog).getByLabelText('Upload a photo'),
    new File(['photo'], 'burger.jpg', { type: 'image/jpeg' }),
  );
  await within(dialog).findByText('Photo uploaded. Save the item to use it.');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  await waitFor(() => expect(shown(dialog)).toBe('https://media.test/pie.svg'));
  expect(within(dialog).queryByText('Photo uploaded. Save the item to use it.')).toBeNull();

  await user.selectOptions(within(dialog).getByLabelText('Image'), 'Uploaded photo');
  expect(shown(dialog)).toBe('https://media.test/p2-400.webp');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'PUT')?.body).toMatchObject({ imageId: 'p2' });
});

test("reloading a changed item clears a failed upload's message", async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [{ ...burger, etag: '"i1-2"' }, pie, soup] })],
    [`PUT ${path}/items/i1`]: problem(412, 'request.precondition_failed'),
  });
  const dialog = await editBurger(user);
  await user.upload(
    within(dialog).getByLabelText('Upload a photo'),
    new File([new Uint8Array(5 * 1024 * 1024 + 1)], 'big.jpg', { type: 'image/jpeg' }),
  );
  expect(await within(dialog).findByText('Choose a photo of up to 5 MB.')).toBeVisible();
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  await waitFor(() =>
    expect(within(dialog).queryByText('Choose a photo of up to 5 MB.')).toBeNull(),
  );
});

test('a refused image shows on the image field', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: problem(400, 'validation_failed', {
      errors: { ImageId: ['This photo is gone. Upload it again.'] },
    }),
  });
  const dialog = await editBurger(user);
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await within(dialog).findByText('This photo is gone. Upload it again.')).toBeVisible();
  expect(within(dialog).getByLabelText('Image')).toHaveFocus();
});

test('a full menu explains itself instead of offering to add', async () => {
  serve({
    ...me,
    [`GET ${path}`]: menu({
      limits: { categories: 2, items: 3, modifierGroups: 30, optionsPerGroup: 30 },
    }),
  });
  open('/manage/menu');

  expect(await screen.findByText(/room for 3 items/, {}, wait)).toBeVisible();
  expect(screen.getByText(/room for 2 categories/)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^Add/ })).toBeNull();
});

test('a read-only menu shows why and offers no changes', async () => {
  serve({
    ...me,
    [`GET ${path}`]: menu({
      canChange: false,
      readOnlyReason: "Your role can't change the menu.",
      textLocked: true,
    }),
  });
  open('/manage/menu');

  const first = await section('Mains');
  expect(screen.getByText("Your role can't change the menu.")).toBeVisible();
  expect(screen.queryByText(/names and descriptions stay as they are/)).toBeNull();
  expect(within(first).queryByRole('button')).toBeNull();
  expect(screen.queryByRole('button', { name: /^(Add|Edit|Archive|Rename|Move)/ })).toBeNull();
});

test('a session that ended while saving goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: menu(), [`PUT ${path}/items/i1`]: signedOutReply() });
  const { history } = open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Save item' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
});

test('without menus.read the nav leaves Menu out and the page names the permission', async () => {
  serve({ 'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['audit.read'] }) });
  open('/manage/menu');

  expect(await screen.findByText('menus.read', {}, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Menu' })).toBeNull();
});

test('nothing else can be changed until a move shows', async () => {
  const user = userEvent.setup();
  let showMove = () => {};
  const shown = new Promise<void>((resolve) => (showMove = resolve));
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      menu(),
      async () => {
        await shown;
        return menu({ categories: [category('c1', 'Mains', ['i2', 'i1']), starters] });
      },
    ],
    [`PUT ${path}/categories/c1/item-order`]: new Response(null, { status: 204 }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Move Burger down in Mains' }, wait));
  await waitFor(() =>
    expect(sent.filter((call) => call.method === 'GET' && call.path === path)).toHaveLength(2),
  );
  await user.click(screen.getByRole('button', { name: 'Move Burger down in Mains' }));
  expect(screen.getByRole('button', { name: 'Rename Mains' })).toBeDisabled();
  expect(screen.getByRole('button', { name: 'Add an item' })).toBeDisabled();

  showMove();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Rename Mains' })).toBeEnabled());
  expect(sent.filter(({ method }) => method === 'PUT')).toHaveLength(1);
});

test('a dialog stays open while it saves', async () => {
  const user = userEvent.setup();
  let finish = () => {};
  const finished = new Promise<void>((resolve) => (finish = resolve));
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: async () => {
      await finished;
      return problem(409, 'request.conflict', { detail: 'Another item has this name.' });
    },
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Save item' }));
  await user.keyboard('{Escape}');
  finish();

  expect(await screen.findByText('Another item has this name.')).toBeVisible();
  await user.keyboard('{Escape}');
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByRole('button', { name: 'Edit Burger' })).toHaveFocus();
});

test('an item saves without a category that is gone', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      menu(),
      menu({ categories: [starters], items: [{ ...burger, categoryIds: [] }, pie, soup] }),
    ],
    [`PUT ${path}/items/i1`]: [
      problem(400, 'request.invalid', { errors: { CategoryIds: ['A category is gone.'] } }),
      Response.json(burger),
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));
  expect(await within(dialog).findByText('A category is gone.')).toBeVisible();
  await waitFor(() => expect(within(dialog).queryByLabelText('Mains')).toBeNull());
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toMatchObject([
    { categoryIds: ['c1'] },
    { categoryIds: [] },
  ]);
});

test('an item whose modifier group is gone offers a reload', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: problem(400, 'request.invalid', {
      errors: { 'ModifierGroups[0].ModifierGroupId': ['Choose one of the groups.'] },
    }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Save item' }));

  expect(await screen.findByRole('button', { name: 'Reload' })).toHaveFocus();
});

test('a preset dish someone else just added gives way to the next one', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ textLocked: true }),
    [`GET ${path}/preset-dishes`]: [
      Response.json([dish('tacos', 'Fish tacos', 1550), dish('pie', 'Apple pie', 800)]),
      Response.json([dish('tacos', 'Fish tacos', 1550, true), dish('pie', 'Apple pie', 800)]),
    ],
    [`POST ${path}/items/from-preset`]: [
      problem(409, 'request.conflict', { detail: 'Fish tacos is on the menu already.' }),
      Response.json(item('i5', 'Apple pie', []), { status: 201 }),
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add a preset dish' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(await within(dialog).findByRole('button', { name: 'Add dish' }));
  expect(await within(dialog).findByText('Fish tacos is on the menu already.')).toBeVisible();
  await waitFor(() => expect(within(dialog).getByLabelText('Price (USD)')).toHaveValue('8.00'));
  expect(within(dialog).getByLabelText('Dish')).toHaveDisplayValue('Apple pie');
  await user.click(within(dialog).getByRole('button', { name: 'Add dish' }));

  expect(await screen.findByText('Apple pie added.')).toHaveFocus();
  expect(sent.filter(({ method }) => method === 'POST').at(-1)?.body).toMatchObject({
    presetKey: 'pie',
    basePrice: usd(800),
  });
});

test('a preset dish added without an answer is named before the next one is offered', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu({ textLocked: true }),
    [`GET ${path}/preset-dishes`]: [
      Response.json([dish('tacos', 'Fish tacos', 1550), dish('pie', 'Apple pie', 800)]),
      Response.json([dish('tacos', 'Fish tacos', 1550, true), dish('pie', 'Apple pie', 800)]),
    ],
    [`POST ${path}/items/from-preset`]: () => Promise.reject(new TypeError('connection lost')),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add a preset dish' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(await within(dialog).findByRole('button', { name: 'Add dish' }));

  expect(await within(dialog).findByText('Fish tacos is on the menu already.')).toBeVisible();
  expect(within(dialog).getByLabelText('Dish')).toHaveDisplayValue('Apple pie');
});

test('a preset dish that was added is never called already on the menu', async () => {
  const user = userEvent.setup();
  let showMenu: () => void = () => undefined;
  const tacos = item('i5', 'Fish tacos', []);
  serve({
    ...me,
    [`GET ${path}`]: [
      menu({ textLocked: true }),
      () =>
        new Promise<Response>((resolve) => {
          showMenu = () => resolve(menu({ textLocked: true, items: [tacos] }));
        }),
    ],
    [`GET ${path}/preset-dishes`]: [
      Response.json([dish('tacos', 'Fish tacos', 1550), dish('pie', 'Apple pie', 800)]),
      Response.json([dish('tacos', 'Fish tacos', 1550, true), dish('pie', 'Apple pie', 800)]),
    ],
    [`POST ${path}/items/from-preset`]: Response.json(tacos, { status: 201 }),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add a preset dish' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(await within(dialog).findByRole('button', { name: 'Add dish' }));
  await waitFor(() =>
    expect(within(dialog).queryByRole('option', { name: 'Fish tacos' })).toBeNull(),
  );

  expect(within(dialog).queryByRole('alert')).toBeNull();
  showMenu();
  expect(await screen.findByText('Fish tacos added.')).toHaveFocus();
});

test('a click beside a form keeps what was typed', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: menu() });
  open('/manage/menu');

  await user.click(within(await section('Mains')).getByRole('button', { name: 'Edit Burger' }));
  await user.type(await screen.findByLabelText('Name'), ' deluxe');
  await user.click(document.querySelector('.fixed.inset-0')!);

  expect(screen.getByLabelText('Name')).toHaveValue('Burger deluxe');
});

test('an add whose answer is lost says it may be saved and reads the menu again', async () => {
  const user = userEvent.setup();
  const cola = item('i4', 'Cola', []);
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ items: [burger, pie, soup, cola] })],
    [`POST ${path}/items`]: () => Promise.reject(new TypeError('connection lost')),
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add an item' }, wait));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByLabelText('Name'), 'Cola');
  await user.type(dialog.getByLabelText('Price (USD)'), '3');
  await user.click(dialog.getByRole('button', { name: 'Add item' }));

  expect(await dialog.findByText(/may have been saved/)).toBeVisible();
  await user.click(dialog.getByRole('button', { name: 'Cancel' }));
  expect(await screen.findByRole('button', { name: 'Edit Cola' })).toBeVisible();
});

test('a reload without a connection says so', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [menu(), () => Promise.reject(new TypeError('offline'))],
    [`PUT ${path}/items/i1`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/menu');
  await user.click(within(await section('Mains')).getByRole('button', { name: 'Edit Burger' }));
  await user.click(await screen.findByRole('button', { name: 'Save item' }));
  const reload = await screen.findByRole('button', { name: 'Reload' });

  onlineManager.setOnline(false);
  try {
    await user.click(reload);
    expect(await screen.findByText(/Couldn't reach the server/)).toBeVisible();
  } finally {
    onlineManager.setOnline(true);
  }
});
