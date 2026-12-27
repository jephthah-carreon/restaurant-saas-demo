import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { austin, chicago, open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const wait = { timeout: 10_000 };
const manager = { ...owner, permissions: ['devices.manage', 'audit.read'] };
const me = { 'GET /api/backoffice/me': Response.json(manager) };
const path = '/api/backoffice/devices';
const device = (id: string, name: string, type: 'pos' | 'kiosk', status: string) => ({
  id,
  storeId: chicago.id,
  storeName: 'Chicago',
  type,
  name,
  status,
  pairingCodeExpiresAt: null,
  readerId: null,
  lastSeenAt: null,
  allowCash: true,
  idleResetSeconds: 90,
  etag: `"etag-${id}"`,
  storeArchived: false,
});
const till = device('d1', 'Front counter', 'pos', 'active');
const kiosk = device('d2', 'Lobby kiosk', 'kiosk', 'unpaired');
const list = (devices: unknown[], extra: Record<string, unknown> = {}) =>
  Response.json({
    devices,
    allowance: { inUse: devices.length, max: 10 },
    canChange: true,
    readOnlyReason: null,
    ...extra,
  });
const rows = () => screen.findByRole('list', { name: 'Devices' }, wait);

test('the page says what it is, shows the allowance and each device', async () => {
  serve({ ...me, [`GET ${path}`]: list([till, kiosk]) });
  open('/manage/devices');

  const devices = await rows();
  expect(within(devices).getByText('POS at Chicago. Active.')).toBeVisible();
  expect(within(devices).getByText('Kiosk at Chicago. Waiting to pair.')).toBeVisible();
  expect(screen.getByText(/POS and kiosk apps aren.t part of this demo/)).toBeVisible();
  expect(screen.getByText(/2 of 10 devices in use/)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Devices' })).toHaveAttribute('aria-current', 'page');
});

test('adding a device sends the chosen store and type and lists it', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [list([]), list([kiosk])],
    [`POST ${path}`]: Response.json(kiosk, { status: 201 }),
  });
  open('/manage/devices');

  expect(await screen.findByText('No devices yet.', {}, wait)).toBeVisible();
  await user.selectOptions(screen.getByLabelText('Device store'), 'Chicago');
  await user.selectOptions(screen.getByLabelText('Type'), 'Kiosk');
  await user.type(screen.getByLabelText('Device name'), ' Lobby kiosk ');
  await user.click(screen.getByRole('button', { name: 'Add device' }));

  expect(await screen.findByText('Lobby kiosk added. Pair it to start using it.')).toHaveFocus();
  expect(within(await rows()).getByText('Lobby kiosk')).toBeVisible();
  expect(screen.getByLabelText('Device name')).toHaveValue('');
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    storeId: chicago.id,
    type: 'kiosk',
    name: 'Lobby kiosk',
  });
});

test('a refused add shows the reason on its field or above the form', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: list([]),
    [`POST ${path}`]: [
      problem(400, 'request.invalid', {
        errors: { StoreId: ['Choose one of the stores you work in.'] },
      }),
      problem(409, 'plan.limit_reached', {
        detail: 'The Standard plan allows 10 devices. Disable one, or ask us about a larger plan.',
      }),
    ],
  });
  open('/manage/devices');

  await user.type(await screen.findByLabelText('Device name', {}, wait), 'Till');
  await user.click(screen.getByRole('button', { name: 'Add device' }));
  expect(await screen.findByText('Choose one of the stores you work in.')).toBeVisible();
  expect(screen.getByLabelText('Device store')).toHaveAttribute('aria-invalid', 'true');

  await user.click(screen.getByRole('button', { name: 'Add device' }));
  expect(await screen.findByRole('alert')).toHaveTextContent('The Standard plan allows 10 devices');
});

test('a name outside the rules is caught before sending', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: list([]) });
  open('/manage/devices');

  await user.type(await screen.findByLabelText('Device name', {}, wait), '   ');
  await user.click(screen.getByRole('button', { name: 'Add device' }));

  expect(await screen.findByText('Enter a name.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'POST')).toBe(false);
});

test('settings save with the device’s version, and a stale version offers a reload', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      list([till]),
      list([{ ...till, name: 'Counter', etag: '"etag-d1b"' }]),
      list([{ ...till, name: 'Front till', allowCash: false, etag: '"etag-d1c"' }]),
    ],
    [`PUT ${path}/d1`]: [
      (request: Request) => {
        ifMatch.push(request.headers.get('If-Match'));
        return problem(412, 'request.precondition_failed');
      },
      (request: Request) => {
        ifMatch.push(request.headers.get('If-Match'));
        return Response.json({ ...till, name: 'Front till', allowCash: false });
      },
    ],
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Settings for Front counter' }, wait));
  const dialog = await screen.findByRole('dialog', { name: 'Settings for Front counter' });
  expect(within(dialog).queryByLabelText(/Start over after/)).toBeNull();
  await user.click(within(dialog).getByLabelText('Takes cash'));
  await user.click(within(dialog).getByRole('button', { name: 'Save device' }));
  expect(await within(dialog).findByText(/Someone changed this device/)).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Reload' })).toHaveFocus();

  await user.click(within(dialog).getByRole('button', { name: 'Reload' }));
  await waitFor(() => expect(within(dialog).getByLabelText('Device name')).toHaveValue('Counter'));
  expect(screen.getByRole('dialog', { name: 'Settings for Counter' })).toBe(dialog);
  await user.clear(within(dialog).getByLabelText('Device name'));
  await user.type(within(dialog).getByLabelText('Device name'), 'Front till');
  await user.click(within(dialog).getByLabelText('Takes cash'));
  await user.click(within(dialog).getByRole('button', { name: 'Save device' }));

  expect(await screen.findByText('Front till saved.')).toHaveFocus();
  expect(ifMatch).toEqual(['"etag-d1"', '"etag-d1b"']);
  expect(sent.filter(({ method }) => method === 'PUT').map(({ body }) => body)).toEqual([
    { name: 'Front counter', allowCash: false, idleResetSeconds: 90, readerId: null },
    { name: 'Front till', allowCash: false, idleResetSeconds: 90, readerId: null },
  ]);
});

test('a kiosk’s idle reset is checked before sending', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...me, [`GET ${path}`]: list([kiosk]) });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Settings for Lobby kiosk' }, wait));
  const dialog = await screen.findByRole('dialog');
  const idle = within(dialog).getByLabelText('Start over after (seconds)');
  await user.clear(idle);
  await user.type(idle, '5');
  await user.click(within(dialog).getByRole('button', { name: 'Save device' }));

  expect(await within(dialog).findByText('Enter between 15 and 600 seconds.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);
});

test('a new code that is refused says so on the page, not behind the question', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [list([till]), list([till])],
    [`POST ${path}/d1/pair`]: problem(409, 'request.conflict', { detail: 'Try that again.' }),
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Pair Front counter' }, wait));
  await user.click(await screen.findByRole('button', { name: 'Get a new code' }));

  expect(await screen.findByText('Try that again.')).toBeVisible();
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('pairing shows the code once, and disabling asks first', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [
      list([till]),
      list([{ ...till, status: 'unpaired' }]),
      list([{ ...till, status: 'disabled' }]),
    ],
    [`POST ${path}/d1/pair`]: Response.json({
      code: 'ABCD2345',
      expiresAt: '2026-12-22T10:15:00Z',
      device: { ...till, status: 'unpaired' },
    }),
    [`POST ${path}/d1/disable`]: Response.json({ ...till, status: 'disabled' }),
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Pair Front counter' }, wait));
  const asks = await screen.findByRole('dialog', { name: 'Pair Front counter again?' });
  expect(sent.some(({ method }) => method === 'POST')).toBe(false);
  await user.click(within(asks).getByRole('button', { name: 'Get a new code' }));
  const code = await screen.findByRole('dialog', { name: 'Pairing code for Front counter' });
  expect(within(code).getByText('ABCD2345')).toBeVisible();
  await user.click(within(code).getByRole('button', { name: 'Done' }));
  expect(within(await rows()).getByText('POS at Chicago. Waiting to pair.')).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Disable Front counter' }));
  await user.click(await screen.findByRole('button', { name: 'Disable device' }));

  expect(await screen.findByText('Front counter is disabled.')).toHaveFocus();
  expect(screen.queryByRole('button', { name: 'Disable Front counter' })).toBeNull();
  expect(sent.filter(({ method }) => method === 'POST').map(({ path }) => path)).toEqual([
    `${path}/d1/pair`,
    `${path}/d1/disable`,
  ]);
});

test('a refused pairing says why', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: list([{ ...till, status: 'disabled' }]),
    [`POST ${path}/d1/pair`]: problem(409, 'plan.limit_reached', {
      detail: 'The Starter plan allows 2 devices. Disable one, or ask us about a larger plan.',
    }),
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Pair Front counter' }, wait));

  expect(await screen.findByRole('alert')).toHaveTextContent('The Starter plan allows 2 devices');
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('a read-only list shows why and offers no changes', async () => {
  serve({
    ...me,
    [`GET ${path}`]: list([till], {
      canChange: false,
      readOnlyReason:
        'Devices are switched off for this restaurant. Ask us to switch them back on.',
    }),
  });
  open('/manage/devices');

  expect(within(await rows()).getByText('Front counter')).toBeVisible();
  expect(screen.getByText(/Devices are switched off/)).toBeVisible();
  expect(screen.queryByRole('button', { name: /Front counter/ })).toBeNull();
  expect(screen.queryByRole('form', { name: 'Add a device' })).toBeNull();
});

test.each([
  ['without devices.manage', { ...owner, permissions: ['audit.read'] }],
  ['when devices are switched off', { ...manager, features: [] }],
])('the nav leaves Devices out %s', async (_, member) => {
  serve({ 'GET /api/backoffice/me': Response.json(member) });
  open('/manage/');

  expect(await screen.findByRole('link', { name: 'Audit log' }, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Devices' })).toBeNull();
});

test('opening Devices without devices.manage shows the missing permission', async () => {
  serve({ 'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['audit.read'] }) });
  open('/manage/devices');

  expect(await screen.findByText('devices.manage', {}, wait)).toBeVisible();
});

test('a member of one store adds devices to it', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'GET /api/backoffice/me': Response.json({
      ...manager,
      stores: { allStores: false, storeIds: [austin.id], open: [austin] },
    }),
    [`GET ${path}`]: list([]),
    [`POST ${path}`]: Response.json(
      { ...till, storeId: austin.id, storeName: 'Austin' },
      { status: 201 },
    ),
  });
  open('/manage/devices');

  await user.type(await screen.findByLabelText('Device name', {}, wait), 'Till');
  await user.click(screen.getByRole('button', { name: 'Add device' }));

  await waitFor(() =>
    expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
      storeId: austin.id,
      type: 'pos',
      name: 'Till',
    }),
  );
});

test.each([
  ['adding', `POST ${path}`, 'Add device'],
  ['disabling', `POST ${path}/d1/disable`, 'Disable device'],
  ['saving settings', `PUT ${path}/d1`, 'Save device'],
])('a session that ended while %s goes to sign-in', async (action, route, button) => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: list([till]), [route]: signedOutReply() });
  const { history } = open('/manage/devices');

  if (action === 'adding') {
    await user.type(await screen.findByLabelText('Device name', {}, wait), 'Till');
  } else if (action === 'disabling') {
    await user.click(await screen.findByRole('button', { name: 'Disable Front counter' }, wait));
  } else {
    await user.click(
      await screen.findByRole('button', { name: 'Settings for Front counter' }, wait),
    );
  }
  await user.click(await screen.findByRole('button', { name: button }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(await screen.findByLabelText('Email')).toBeVisible();
});

test('an add refused because devices were switched off reloads the list as read-only', async () => {
  const user = userEvent.setup();
  const reason = 'Devices are switched off for this restaurant. Ask us to switch them back on.';
  serve({
    ...me,
    [`GET ${path}`]: [list([]), list([], { canChange: false, readOnlyReason: reason })],
    [`POST ${path}`]: problem(409, 'feature.off', { detail: reason }),
  });
  open('/manage/devices');

  await user.type(await screen.findByLabelText('Device name', {}, wait), 'Till');
  await user.click(screen.getByRole('button', { name: 'Add device' }));

  await waitFor(() => expect(screen.queryByRole('button', { name: 'Add device' })).toBeNull());
  expect(screen.getByText(reason)).toBeVisible();
});

test('a refused save shows why in the dialog and reloads the list', async () => {
  const user = userEvent.setup();
  const reason = 'Devices are switched off for this restaurant. Ask us to switch them back on.';
  const sent = serve({
    ...me,
    [`GET ${path}`]: list([till]),
    [`PUT ${path}/d1`]: problem(409, 'feature.off', { detail: reason }),
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Settings for Front counter' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save device' }));

  expect(await within(dialog).findByText(reason)).toBeVisible();
  await waitFor(() =>
    expect(
      sent.filter(({ method, path: sentPath }) => method === 'GET' && sentPath === path),
    ).toHaveLength(2),
  );
});

test('reloading a device that left your stores says so', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    [`GET ${path}`]: [list([till]), list([])],
    [`PUT ${path}/d1`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/devices');

  await user.click(await screen.findByRole('button', { name: 'Settings for Front counter' }, wait));
  const dialog = await screen.findByRole('dialog');
  await user.click(within(dialog).getByRole('button', { name: 'Save device' }));
  await user.click(await within(dialog).findByRole('button', { name: 'Reload' }));

  expect(await within(dialog).findByText(/no longer in your stores/)).toBeVisible();
  expect(within(dialog).getByRole('button', { name: 'Save device' })).toBeDisabled();
});

test('a device in an archived store can only be disabled', async () => {
  serve({
    ...me,
    [`GET ${path}`]: list([{ ...till, storeArchived: true }]),
  });
  open('/manage/devices');

  const row = within(await rows()).getByRole('listitem');

  expect(row).toHaveTextContent('Chicago (archived store)');
  expect(within(row).getByRole('button', { name: 'Disable Front counter' })).toBeVisible();
  expect(within(row).queryByRole('button', { name: 'Pair Front counter' })).toBeNull();
  expect(within(row).queryByRole('button', { name: 'Settings for Front counter' })).toBeNull();
});

test('a page that broke on its data reads it again on Try again', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  let answerSession = () => {};
  const slowSession = new Promise<Response>((resolve) => {
    answerSession = () => resolve(Response.json(manager));
  });
  serve({
    'GET /api/backoffice/me': [Response.json(manager), () => slowSession],
    [`GET ${path}`]: [list([till], { allowance: null }), list([till])],
  });
  open('/manage/devices');

  await userEvent.click(await screen.findByRole('button', { name: 'Try again' }, wait));

  expect(screen.getByRole('navigation', { name: 'Back office' })).toBeVisible();
  answerSession();

  expect(within(await rows()).getByText('POS at Chicago. Active.')).toBeVisible();
});
