import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve } from '../../test/serve';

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
const option = (id: string, name: string, price = 0, extra = {}) => ({
  id,
  name,
  priceDelta: usd(price),
  taxCategoryId: null as string | null,
  linkedMenuItemId: null as string | null,
  isDefault: false,
  ...extra,
});
const side = {
  id: 'g1',
  name: 'Choose a side',
  kitchenName: null as string | null,
  minSelections: 1,
  maxSelections: 1 as number | null,
  freeSelections: 0,
  options: [option('o1', 'Fries', 0, { isDefault: true }), option('o2', 'Onion rings', 200)],
  etag: '"g1-1"',
};
const extras = {
  id: 'g2',
  name: 'Add extras',
  kitchenName: 'XTRA',
  minSelections: 0,
  maxSelections: null as number | null,
  freeSelections: 2,
  options: [option('o3', 'Cheddar', 150)],
  etag: '"g2-1"',
};
const burger = {
  id: 'i1',
  name: 'Burger',
  description: null,
  basePrice: usd(1450),
  taxCategoryId: 't-food',
  dietaryTags: [],
  categoryIds: [],
  modifierGroups: [{ modifierGroupId: 'g1', minSelections: null, maxSelections: null }] as {
    modifierGroupId: string;
    minSelections: number | null;
    maxSelections: number | null;
  }[],
  etag: '"i1-1"',
};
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
    categories: [],
    items: [burger],
    modifierGroups: [extras, side],
    presetImages: [],
    limits: { categories: 10, items: 50, modifierGroups: 30, optionsPerGroup: 30 },
    ...extra,
  });
const row = async (name: string) => {
  const heading = await screen.findByRole('heading', { level: 2, name }, wait);
  return heading.closest('li')!;
};
const optionRow = (dialog: HTMLElement, name: string) =>
  within(dialog).getByRole('group', { name });

test('modifier groups show their rule, options and how many items offer them', async () => {
  serve({ ...me, [`GET ${path}`]: menu() });
  open('/manage/menu/modifiers');

  const first = await row('Choose a side');
  expect(within(first).getByText('Choose 1')).toBeVisible();
  expect(within(first).getByText('Fries, Onion rings (+$2.00)')).toBeVisible();
  expect(within(first).getByText('On 1 item')).toBeVisible();
  const second = await row('Add extras');
  expect(within(second).getByText('Choose any number, first 2 free')).toBeVisible();
  expect(within(second).getByText('The kitchen sees XTRA')).toBeVisible();
  expect(within(second).getByText('Not on any item')).toBeVisible();
  const trail = within(screen.getByRole('navigation', { name: 'Breadcrumb' }));
  expect(trail.getByRole('link', { name: 'Menu' })).toBeVisible();
  expect(trail.getByText('Modifier groups')).toBeVisible();
});

test('the menu page links to its modifier groups', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: menu() });
  open('/manage/menu');

  await user.click(await screen.findByRole('link', { name: 'Modifier groups' }, wait));

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Modifier groups' }, wait),
  ).toBeVisible();
});

test('adding a group sends its limits and options in order', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ modifierGroups: [] }),
    [`POST ${path}/modifier-groups`]: Response.json({ ...side, name: 'Size' }, { status: 201 }),
  });
  open('/manage/menu/modifiers');

  expect(await screen.findByText('There are no modifier groups yet.', {}, wait)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Add a modifier group' }));
  const dialog = await screen.findByRole('dialog', { name: 'Add a modifier group' });
  await user.type(within(dialog).getByLabelText('Name'), 'Size');
  await user.clear(within(dialog).getByLabelText('Choose at least'));
  await user.type(within(dialog).getByLabelText('Choose at least'), '1');
  await user.type(within(dialog).getByLabelText('Choose at most'), '1');

  const first = optionRow(dialog, 'Option 1');
  await user.type(within(first).getByLabelText('Option name'), 'Regular');
  await user.click(within(first).getByLabelText('Chosen to start with'));
  await user.click(within(dialog).getByRole('button', { name: 'Add an option' }));
  const second = optionRow(dialog, 'Option 2');
  expect(within(second).getByLabelText('Option name')).toHaveFocus();
  await user.type(within(second).getByLabelText('Option name'), 'Large');
  await user.clear(within(second).getByLabelText('Adds to the price (USD)'));
  await user.type(within(second).getByLabelText('Adds to the price (USD)'), '1.50');
  await user.selectOptions(within(second).getByLabelText('Tax category'), 'Soft drinks');
  await user.click(within(dialog).getByRole('button', { name: 'Add group' }));

  expect(await screen.findByText('Size added.')).toHaveFocus();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    name: 'Size',
    kitchenName: null,
    minSelections: 1,
    maxSelections: 1,
    freeSelections: 0,
    options: [
      { ...option('', 'Regular', 0, { isDefault: true }), id: null },
      { ...option('', 'Large', 150, { taxCategoryId: 't-drink' }), id: null },
    ],
  });
});

test('editing a group reprices, reorders, adds and removes options under its version', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const rings = option('o2', 'Onion rings', 200, { linkedMenuItemId: 'i1' });
  const three = { ...side, options: [side.options[0], rings, option('o4', 'Soup', 100)] };
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ modifierGroups: [three] }),
    [`PUT ${path}/modifier-groups/g1`]: (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      return Response.json(three);
    },
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Edit Choose a side' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Edit Choose a side' });
  const price = within(optionRow(dialog, 'Option 2')).getByLabelText('Adds to the price (USD)');
  expect(price).toHaveValue('2.00');
  await user.clear(price);
  await user.type(price, '2.50');
  await user.click(within(dialog).getByRole('button', { name: 'Move Onion rings up' }));
  expect(within(optionRow(dialog, 'Option 1')).getByLabelText('Option name')).toHaveValue(
    'Onion rings',
  );
  expect(within(dialog).getByRole('button', { name: 'Move Onion rings up' })).toHaveFocus();
  await user.click(within(dialog).getByRole('button', { name: 'Remove Soup' }));
  expect(within(dialog).getByRole('button', { name: 'Add an option' })).toHaveFocus();
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));

  expect(await screen.findByText('Choose a side saved.')).toHaveFocus();
  expect(ifMatch).toEqual(['"g1-1"']);
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    name: 'Choose a side',
    kitchenName: null,
    minSelections: 1,
    maxSelections: 1,
    freeSelections: 0,
    options: [{ ...rings, priceDelta: usd(250) }, option('o1', 'Fries', 0, { isDefault: true })],
  });
});

test('wrong values and refusals show on their own fields', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/modifier-groups/g1`]: [
      problem(400, 'request.invalid', {
        errors: {
          MaxSelections: ["A customer can't choose at least 1 and at most 0."],
          'Options[1].PriceDelta': ['Enter a price from 0 to 10000.'],
        },
      }),
      problem(400, 'request.invalid', {
        errors: { Options: ['2 options start chosen, but a customer can choose at most 1.'] },
      }),
    ],
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Edit Choose a side' }, wait));
  const dialog = await screen.findByRole('dialog');
  const least = within(dialog).getByLabelText('Choose at least');
  await user.clear(least);
  await user.type(least, 'one');
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  expect(await within(dialog).findByText('Enter a whole number.')).toBeVisible();

  await user.clear(least);
  await user.type(least, '1');
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  expect(await within(dialog).findByText(/at least 1 and at most 0/)).toBeVisible();
  expect(
    within(optionRow(dialog, 'Option 2')).getByText('Enter a price from 0 to 10000.'),
  ).toBeVisible();

  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  expect(await within(dialog).findByText(/2 options start chosen/)).toBeVisible();
});

test('a group someone else changed offers a reload', async () => {
  const user = userEvent.setup();
  const fresh = { ...side, options: [option('o9', 'Salad')], etag: '"g1-2"' };
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ modifierGroups: [fresh] })],
    [`PUT ${path}/modifier-groups/g1`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Edit Choose a side' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  await waitFor(() =>
    expect(within(optionRow(dialog, 'Option 1')).getByLabelText('Option name')).toHaveValue(
      'Salad',
    ),
  );
  expect(within(dialog).queryByRole('group', { name: 'Option 2' })).toBeNull();
});

test('archiving a group names the items that lose it', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ modifierGroups: [extras] })],
    [`DELETE ${path}/modifier-groups/g1`]: new Response(null, { status: 204 }),
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Archive Choose a side' }, wait));
  expect(await screen.findByText(/comes off 1 item/)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Archive group' }));

  expect(await screen.findByText('Choose a side archived.')).toHaveFocus();
  expect(screen.queryByRole('heading', { name: 'Choose a side' })).toBeNull();
});

test('archiving a group says which combos go on sale without it', async () => {
  const user = userEvent.setup();
  const meal = { ...burger, id: 'i2', kind: 'combo', name: 'Burger meal' };
  serve({ ...me, [`GET ${path}`]: menu({ items: [burger, meal] }) });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Archive Choose a side' }, wait));

  expect(
    await screen.findByText(
      /comes off 2 items\. Burger meal will be sold without this choice, at the same price\./,
    ),
  ).toBeVisible();
});

test('a shared demo restaurant changes prices and limits, not names or options', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: menu({ textLocked: true }) });
  open('/manage/menu/modifiers');

  expect(await screen.findByText(/names and options stay as they are/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Add|Archive)/ })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Edit Choose a side' }));
  const dialog = await screen.findByRole('dialog');
  expect(within(dialog).getByLabelText('Name')).toHaveAttribute('readonly');
  expect(within(dialog).getByLabelText('Name in the kitchen')).toHaveAttribute('readonly');
  const first = optionRow(dialog, 'Option 1');
  expect(within(first).getByLabelText('Option name')).toHaveAttribute('readonly');
  expect(within(first).getByLabelText('Adds to the price (USD)')).not.toHaveAttribute('readonly');
  expect(within(dialog).queryByRole('button', { name: /^(Remove|Add an option)/ })).toBeNull();
  expect(within(dialog).getByRole('button', { name: 'Move Fries down' })).toBeEnabled();
});

test('a read-only or full list offers no additions', async () => {
  serve({
    ...me,
    [`GET ${path}`]: [
      menu({ canChange: false, readOnlyReason: "Your role can't change the menu." }),
    ],
  });
  open('/manage/menu/modifiers');

  expect(await screen.findByText("Your role can't change the menu.", {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Add|Edit|Archive)/ })).toBeNull();
});

test('a menu with no room for groups says so', async () => {
  serve({
    ...me,
    [`GET ${path}`]: menu({
      limits: { categories: 10, items: 50, modifierGroups: 2, optionsPerGroup: 2 },
    }),
  });
  const user = userEvent.setup();
  open('/manage/menu/modifiers');

  expect(await screen.findByText(/room for 2 modifier groups/, {}, wait)).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Edit Choose a side' }));
  expect(await screen.findByText('A group has room for 2 options.')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Add an option' })).toBeNull();
});

test('an item attaches, sorts, limits and drops its groups', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu(),
    [`PUT ${path}/items/i1`]: [
      problem(400, 'request.invalid', {
        errors: { 'ModifierGroups[0].MaxSelections': ['Enter 1 or more.'] },
      }),
      Response.json(burger),
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Edit Burger' }, wait));
  const dialog = await screen.findByRole('dialog');
  expect(within(dialog).getByRole('group', { name: 'Choose a side' })).toBeVisible();
  await user.selectOptions(within(dialog).getByLabelText('Add a modifier group'), 'Add extras');
  await user.click(within(dialog).getByRole('button', { name: 'Add to item' }));
  const added = within(dialog).getByRole('group', { name: 'Add extras' });
  await user.type(within(added).getByLabelText('Choose at most'), '3');
  await user.click(within(dialog).getByRole('button', { name: 'Move Add extras up' }));
  // Every group is on the item now, so there is nothing left to add.
  expect(within(dialog).queryByLabelText('Add a modifier group')).toBeNull();
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(
    await within(within(dialog).getByRole('group', { name: 'Add extras' })).findByText(
      'Enter 1 or more.',
    ),
  ).toBeVisible();
  await user.click(within(dialog).getByRole('button', { name: 'Remove Choose a side' }));
  expect(within(dialog).getByLabelText('Add a modifier group')).toHaveFocus();
  await user.click(within(dialog).getByRole('button', { name: 'Save item' }));

  expect(await screen.findByText('Burger saved.')).toHaveFocus();
  expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toMatchObject([
    {
      modifierGroups: [
        { modifierGroupId: 'g2', minSelections: null, maxSelections: 3 },
        { modifierGroupId: 'g1', minSelections: null, maxSelections: null },
      ],
    },
    { modifierGroups: [{ modifierGroupId: 'g2', minSelections: null, maxSelections: 3 }] },
  ]);
});

test('a new item keeps what was typed when one of its groups is archived meanwhile', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [menu(), menu({ modifierGroups: [extras] })],
    [`POST ${path}/items`]: [
      problem(400, 'request.invalid', {
        errors: { 'ModifierGroups[0].ModifierGroupId': ["Choose the menu's modifier groups."] },
      }),
      Response.json({ ...burger, name: 'Wrap' }, { status: 201 }),
    ],
  });
  open('/manage/menu');

  await user.click(await screen.findByRole('button', { name: 'Add an item' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.type(within(dialog).getByLabelText('Name'), 'Wrap');
  await user.type(within(dialog).getByLabelText('Price (USD)'), '9.50');
  for (const name of ['Choose a side', 'Add extras']) {
    await user.selectOptions(within(dialog).getByLabelText('Add a modifier group'), name);
    await user.click(within(dialog).getByRole('button', { name: 'Add to item' }));
  }
  await user.click(within(dialog).getByRole('button', { name: 'Add item' }));
  expect(await within(dialog).findByText(/what you entered stays/)).toBeVisible();
  await user.click(within(dialog).getByRole('button', { name: 'Reload' }));

  await waitFor(() =>
    expect(within(dialog).queryByRole('group', { name: 'Choose a side' })).toBeNull(),
  );
  expect(within(dialog).getByRole('group', { name: 'Add extras' })).toBeVisible();
  expect(within(dialog).getByLabelText('Name')).toHaveValue('Wrap');
  await user.click(within(dialog).getByRole('button', { name: 'Add item' }));

  expect(await screen.findByText('Wrap added.')).toHaveFocus();
  expect(sent.filter(({ method }) => method === 'POST').at(-1)?.body).toMatchObject({
    name: 'Wrap',
    modifierGroups: [{ modifierGroupId: 'g2' }],
  });
});

test('a group can be made of menu items, for a combo', async () => {
  const user = userEvent.setup();
  const meal = { ...burger, id: 'i2', kind: 'combo', name: 'Meal', modifierGroups: [] };
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({ items: [{ ...burger, kind: 'standard' }, meal] }),
    [`POST ${path}/modifier-groups`]: [
      problem(400, 'request.invalid', {
        errors: {
          'Options[0].LinkedMenuItemId': ['This item is no longer on the menu. Choose another.'],
        },
      }),
      Response.json({ ...side, name: 'Main' }, { status: 201 }),
    ],
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Add a modifier group' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Add a modifier group' });
  await user.type(within(dialog).getByLabelText('Name'), 'Main');
  const fields = within(optionRow(dialog, 'Option 1'));
  const item = fields.getByLabelText('Menu item');
  expect(
    within(item)
      .getAllByRole('option')
      .map((choice) => choice.textContent),
  ).toEqual(['None, a choice of its own', 'Burger']);
  expect(fields.getByLabelText('Tax category')).toBeVisible();
  await user.selectOptions(fields.getByLabelText('Tax category'), 'Soft drinks');
  await user.selectOptions(item, 'Burger');
  expect(fields.getByLabelText('Option name')).toHaveValue('Burger');
  expect(fields.queryByLabelText('Tax category')).toBeNull();
  await user.click(within(dialog).getByRole('button', { name: 'Add group' }));

  expect(await fields.findByText(/no longer on the menu/)).toBeVisible();
  await user.click(within(dialog).getByRole('button', { name: 'Add group' }));
  expect(await screen.findByText('Main added.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'POST')?.body).toMatchObject({
    options: [{ name: 'Burger', linkedMenuItemId: 'i1', taxCategoryId: null }],
  });
});

test('choosing a menu item keeps a name that was typed, and an archived one is named as such', async () => {
  const user = userEvent.setup();
  const main = {
    ...side,
    name: 'Main',
    options: [option('o1', 'Old burger', 0, { linkedMenuItemId: 'i9' })],
  };
  serve({
    ...me,
    [`GET ${path}`]: menu({ items: [{ ...burger, kind: 'standard' }], modifierGroups: [main] }),
  });
  open('/manage/menu/modifiers');

  const summary = await row('Main');
  expect(within(summary).getByText('Made of menu items, for combos')).toBeVisible();
  await user.click(within(summary).getByRole('button', { name: 'Edit Main' }));
  const fields = within(optionRow(await screen.findByRole('dialog'), 'Option 1'));
  expect(fields.getByLabelText('Menu item')).toHaveDisplayValue('An item that was archived');
  await user.selectOptions(fields.getByLabelText('Menu item'), 'Burger');
  expect(fields.getByLabelText('Option name')).toHaveValue('Old burger');
});

test('choosing another menu item changes the name that came from the one before', async () => {
  const user = userEvent.setup();
  const long = 'Pie with a name that is longer than an option can have, so it is cut';
  const items = [
    { ...burger, kind: 'standard' },
    { ...burger, id: 'i2', kind: 'standard', name: long },
  ];
  serve({ ...me, [`GET ${path}`]: menu({ items }) });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Add a modifier group' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Add a modifier group' });
  const fields = within(optionRow(dialog, 'Option 1'));
  const [item, name] = [fields.getByLabelText('Menu item'), fields.getByLabelText('Option name')];
  await user.selectOptions(item, long);
  expect(name).toHaveValue(long.slice(0, 60));
  await user.selectOptions(item, 'Burger');
  expect(name).toHaveValue('Burger');
  await user.selectOptions(item, 'None, a choice of its own');
  expect(name).toHaveValue('Burger');
  await user.selectOptions(item, long);
  expect(name).toHaveValue(long.slice(0, 60));
  await user.selectOptions(item, 'Burger');
  await user.type(name, ' deluxe');
  await user.selectOptions(item, long);
  expect(name).toHaveValue('Burger deluxe');
});

test('an item archived while it is chosen is shown as such, and can be let go', async () => {
  const user = userEvent.setup();
  const items = [
    { ...burger, kind: 'standard' },
    { ...burger, id: 'i2', kind: 'standard', name: 'Pie' },
  ];
  const sent = serve({
    ...me,
    [`GET ${path}`]: [menu({ items }), menu({ items: items.slice(1) })],
    [`POST ${path}/modifier-groups`]: [
      problem(400, 'request.invalid', {
        errors: {
          'Options[0].LinkedMenuItemId': ['This item is no longer on the menu. Choose another.'],
        },
      }),
      Response.json({ ...side, name: 'Main' }, { status: 201 }),
    ],
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Add a modifier group' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Add a modifier group' });
  await user.type(within(dialog).getByLabelText('Name'), 'Main');
  const fields = within(optionRow(dialog, 'Option 1'));
  await user.selectOptions(fields.getByLabelText('Menu item'), 'Burger');
  await user.click(within(dialog).getByRole('button', { name: 'Add group' }));

  await waitFor(() =>
    expect(fields.getByLabelText('Menu item')).toHaveDisplayValue('An item that was archived'),
  );
  await user.selectOptions(fields.getByLabelText('Menu item'), 'None, a choice of its own');
  await user.click(within(dialog).getByRole('button', { name: 'Add group' }));
  expect(await screen.findByText('Main added.')).toHaveFocus();
  expect(sent.findLast(({ method }) => method === 'POST')?.body).toMatchObject({
    options: [{ name: 'Burger', linkedMenuItemId: null }],
  });
});

test('a shared demo restaurant shows what an option stands for and keeps it', async () => {
  const user = userEvent.setup();
  const main = {
    ...side,
    options: [option('o1', 'Burger', 0, { linkedMenuItemId: 'i1' }), option('o2', 'Dip')],
  };
  const sent = serve({
    ...me,
    [`GET ${path}`]: menu({
      textLocked: true,
      items: [{ ...burger, kind: 'standard' }],
      modifierGroups: [main],
    }),
    [`PUT ${path}/modifier-groups/g1`]: Response.json(main),
  });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Edit Choose a side' }, wait));
  const dialog = await screen.findByRole('dialog');
  expect(within(optionRow(dialog, 'Option 1')).getByText('Stands for Burger')).toBeVisible();
  expect(within(dialog).queryByLabelText('Menu item')).toBeNull();
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  await waitFor(() =>
    expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
      options: [{ linkedMenuItemId: 'i1' }, { linkedMenuItemId: null }],
    }),
  );
});

test("an option's error follows its own value", async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: menu() });
  open('/manage/menu/modifiers');

  await user.click(await screen.findByRole('button', { name: 'Edit Choose a side' }, wait));
  const dialog = await screen.findByRole('dialog');
  const price = (name: string) =>
    within(optionRow(dialog, name)).getByLabelText('Adds to the price (USD)');
  await user.clear(price('Option 1'));
  await user.clear(price('Option 2'));
  await user.click(within(dialog).getByRole('button', { name: 'Save group' }));
  await waitFor(() => expect(within(dialog).getAllByText(/^Enter a price/)).toHaveLength(2));

  await user.type(price('Option 1'), '2');
  await waitFor(() => expect(within(dialog).getAllByText(/^Enter a price/)).toHaveLength(1));
  await user.clear(price('Option 1'));
  await waitFor(() => expect(within(dialog).getAllByText(/^Enter a price/)).toHaveLength(2));
});
