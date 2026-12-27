import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { chicago, open, owner, problem, serve } from '../../test/serve';

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const manager = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['stores.read', 'stores.hours.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  }),
};
const path = `/api/backoffice/stores/${chicago.id}/ordering`;
const base = {
  storeId: chicago.id,
  storeName: 'Chicago',
  webPickup: true,
  webScheduledPickup: true,
  webDelivery: true,
  webTable: false,
  posDineIn: true,
  posPickup: true,
  kioskDineIn: true,
  kioskPickup: false,
  prepMinutes: 20,
  slotMinutes: 15,
  ordersPerSlot: 10,
  canChange: true,
  readOnlyReason: null as string | null,
  etag: '"o-1"',
};
const ordering = (extra: Partial<typeof base> = {}) => Response.json({ ...base, ...extra });
const group = (name: string) => screen.findByRole('group', { name }, wait);
const save = () => screen.getByRole('button', { name: 'Save ordering settings' });

test('the page shows which orders the store takes, from where', async () => {
  serve({ ...manager, [`GET ${path}`]: ordering() });
  open('/manage/ordering');

  const online = within(await group('Online'));
  expect(online.getByLabelText('Pickup')).toBeChecked();
  expect(online.getByLabelText('Let customers choose a pickup time')).toBeChecked();
  expect(online.getByLabelText('Delivery')).toBeChecked();
  expect(online.getByLabelText('Table orders with a QR code')).not.toBeChecked();
  expect(within(await group('POS')).getAllByRole('checkbox')).toHaveLength(2);
  expect(within(await group('Kiosk')).getByLabelText('Takeaway')).not.toBeChecked();
  expect(screen.getByLabelText('Preparation time (minutes)')).toHaveValue('20');
  expect(screen.getByLabelText('Pickup slot length')).toHaveValue('15');
  expect(screen.getByLabelText('Orders per slot')).toHaveValue('10');
  expect(screen.getByRole('link', { name: 'Ordering' })).toHaveAttribute('aria-current', 'page');
});

test('a plan without delivery says so and keeps the setting', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'GET /api/backoffice/me': Response.json({
      ...owner,
      permissions: ['stores.read', 'stores.hours.write'],
      stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
      features: ['devices'],
    }),
    [`GET ${path}`]: ordering({ webPickup: false, webScheduledPickup: false }),
    [`PUT ${path}`]: ordering(),
  });
  open('/manage/ordering');

  const online = within(await group('Online'));
  expect(online.getByText(/^Delivery is not in this restaurant.s plan\.$/)).toBeVisible();
  expect(online.queryByLabelText('Delivery')).toBeNull();
  expect(online.getByText(/^Online ordering is off/)).toBeVisible();
  await user.click(save());

  await vi.waitFor(() =>
    expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({ webDelivery: true }),
  );
});

test('an order type is switched off and saved under the version that was read', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...manager,
    [`GET ${path}`]: ordering(),
    [`PUT ${path}`]: async (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      const body = (await request.json()) as Partial<typeof base>;
      return ordering({ ...body, etag: `"o-${ifMatch.length + 1}"` });
    },
  });
  open('/manage/ordering');

  await user.click(await screen.findByLabelText('Delivery', {}, wait));
  const prep = screen.getByLabelText('Preparation time (minutes)');
  await user.clear(prep);
  await user.type(prep, '35');
  await user.selectOptions(screen.getByLabelText('Pickup slot length'), '30');
  await user.click(save());

  expect(await screen.findByText('Ordering settings saved.', {}, wait)).toHaveFocus();
  expect(screen.getByLabelText('Delivery')).not.toBeChecked();
  await user.click(save());
  await vi.waitFor(() => expect(ifMatch).toEqual(['"o-1"', '"o-2"']));
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    webPickup: true,
    webScheduledPickup: true,
    webDelivery: false,
    webTable: false,
    posDineIn: true,
    posPickup: true,
    kioskDineIn: true,
    kioskPickup: false,
    prepMinutes: 35,
    slotMinutes: 30,
    ordersPerSlot: 10,
  });
});

test('choosing a pickup time goes off with pickup, and stays off until pickup is back', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: ordering(),
    [`PUT ${path}`]: ordering({ webPickup: false, webScheduledPickup: false }),
  });
  open('/manage/ordering');

  const pickup = await screen.findByLabelText('Pickup', {}, wait);
  const scheduled = screen.getByLabelText('Let customers choose a pickup time');
  await user.click(pickup);
  expect(scheduled).not.toBeChecked();
  expect(scheduled).toBeDisabled();
  await user.click(save());
  await screen.findByText('Ordering settings saved.', {}, wait);
  expect(sent.find(({ method }) => method === 'PUT')?.body).toMatchObject({
    webPickup: false,
    webScheduledPickup: false,
  });
  await user.click(pickup);
  expect(scheduled).toBeEnabled();
});

test('with every online order off, the page says the storefront takes none', async () => {
  const user = userEvent.setup();
  serve({ ...manager, [`GET ${path}`]: ordering({ webDelivery: false }) });
  open('/manage/ordering');

  await screen.findByLabelText('Pickup', {}, wait);
  const paused = 'Online ordering is off: customers can only read the menu.';
  expect(screen.queryByText(paused)).toBeNull();
  await user.click(screen.getByLabelText('Pickup'));
  expect(screen.getByText(paused)).toBeVisible();
});

test('numbers out of range are refused before they are sent, and a refusal shows on its field', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: ordering(),
    [`PUT ${path}`]: problem(400, 'request.invalid', {
      errors: { OrdersPerSlot: ['Enter from 1 to 100 orders.'] },
    }),
  });
  open('/manage/ordering');

  const prep = await screen.findByLabelText('Preparation time (minutes)', {}, wait);
  await user.clear(prep);
  await user.type(prep, '4');
  await user.click(save());
  expect(await screen.findByText('Enter from 5 to 120 minutes.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);

  await user.clear(prep);
  await user.type(prep, '20');
  await user.click(save());
  expect(await screen.findByText('Enter from 1 to 100 orders.')).toBeVisible();
  expect(screen.getByLabelText('Orders per slot')).toHaveFocus();
});

test('a refusal about a switch shows above the form, without the last save still said', async () => {
  const user = userEvent.setup();
  let saves = 0;
  serve({
    ...manager,
    [`GET ${path}`]: ordering(),
    [`PUT ${path}`]: () =>
      saves++ === 0
        ? ordering()
        : problem(400, 'request.invalid', {
            errors: { WebTable: ['This store has no tables yet.'] },
          }),
  });
  open('/manage/ordering');

  await screen.findByLabelText('Pickup', {}, wait);
  await user.click(save());
  await screen.findByText('Ordering settings saved.', {}, wait);
  await user.click(save());

  expect(await screen.findByText('This store has no tables yet.', {}, wait)).toBeVisible();
  expect(screen.queryByText('Ordering settings saved.')).toBeNull();
});

test("someone else's change is shown before this one is made again", async () => {
  const user = userEvent.setup();
  let reads = 0;
  serve({
    ...manager,
    [`GET ${path}`]: () => ordering(reads++ === 0 ? {} : { prepMinutes: 45, etag: '"o-9"' }),
    [`PUT ${path}`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/ordering');

  await user.click(await screen.findByLabelText('Delivery', {}, wait));
  await user.click(save());
  await user.click(await screen.findByRole('button', { name: 'Reload' }, wait));

  await vi.waitFor(() =>
    expect(screen.getByLabelText('Preparation time (minutes)')).toHaveValue('45'),
  );
  expect(screen.getByLabelText('Delivery')).toBeChecked();
  expect(save()).toBeEnabled();
});

test('someone who can only look sees why, with nothing to change', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: ordering({
      canChange: false,
      readOnlyReason: "Your role can't change ordering settings.",
    }),
  });
  open('/manage/ordering');

  expect(
    await screen.findByText("Your role can't change ordering settings.", {}, wait),
  ).toBeVisible();
  expect(screen.getByLabelText('Delivery')).toBeDisabled();
  expect(screen.queryByRole('button', { name: 'Save ordering settings' })).toBeNull();
});
