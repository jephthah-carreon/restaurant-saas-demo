import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { sessionKey } from '../../shared/session';
import { austin, chicago, open, owner, serve, signedOutReply } from '../../test/serve';

const live = vi.hoisted((): { doubt: (() => void) | undefined } => ({ doubt: undefined }));

vi.mock('../../lib/realtime/live-updates', () => ({
  watchAccess: (onDoubt: () => void) => {
    live.doubt = onDoubt;
    return () => (live.doubt = undefined);
  },
  watchOrders: () => () => {},
}));

beforeEach(() => {
  live.doubt = undefined;
});
afterEach(() => vi.unstubAllGlobals());

const me = 'GET /api/backoffice/me';
const security = 'GET /api/backoffice/settings/security';
const settings = () => Response.json({ requireStaffMfa: false });

test('a changed role reaches the open page: its menu, and the page it may no longer see', async () => {
  serve({
    [me]: [
      Response.json({ ...owner, permissions: ['audit.read', 'settings.read'] }),
      Response.json({ ...owner, permissions: ['menus.read'], version: '2' }),
    ],
    'GET /api/backoffice/settings/taxes': Response.json({}),
    'GET /api/backoffice/notices/': Response.json({ items: [], unread: 0 }),
  });
  open('/manage/settings/taxes');
  expect(await screen.findByRole('link', { name: 'Taxes' })).toBeVisible();
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());

  expect(await screen.findByRole('link', { name: 'Menu' })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Taxes' })).not.toBeInTheDocument();
  expect(await screen.findByRole('heading', { level: 1, name: /access/i })).toBeVisible();
});

test('another member signing in elsewhere has the open page checked for them', async () => {
  serve({
    [me]: [
      Response.json({ ...owner, permissions: ['menus.read'] }),
      Response.json({
        ...owner,
        membershipId: 'm-2',
        permissions: ['settings.read'],
        version: '2',
      }),
    ],
    'GET /api/backoffice/settings/taxes': Response.json({}),
    'GET /api/backoffice/notices/': Response.json({ items: [], unread: 0 }),
  });
  open('/manage/settings/taxes');
  expect(await screen.findByRole('heading', { level: 1, name: /access/i })).toBeVisible();
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());

  expect(await screen.findByRole('link', { name: 'Taxes' })).toBeVisible();
  await waitFor(() =>
    expect(screen.queryByRole('heading', { level: 1, name: /access/i })).not.toBeInTheDocument(),
  );
});

test('what the page shows is read again only when the member can do something else', async () => {
  const sent = serve({
    [me]: [Response.json(owner), Response.json(owner), Response.json({ ...owner, version: '2' })],
    [security]: settings,
    'GET /api/backoffice/notices/': Response.json({ items: [], unread: 0 }),
  });
  const { queryClient } = open('/manage/settings/security');
  const reads = (path: string) => sent.filter((request) => request.path === path).length;
  await waitFor(() => expect(reads('/api/backoffice/settings/security')).toBe(1));
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());
  await waitFor(() => expect(queryClient.getQueryState(sessionKey)?.dataUpdateCount).toBe(2));
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
  expect(reads('/api/backoffice/settings/security')).toBe(1);

  act(() => live.doubt?.());
  await waitFor(() => expect(reads('/api/backoffice/settings/security')).toBe(2));
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
  expect(reads('/api/backoffice/settings/security')).toBe(2);
});

test('a half-filled form keeps what was typed when the member may still use it', async () => {
  const user = userEvent.setup();
  const manager = {
    ...owner,
    permissions: ['stores.read', 'stores.hours.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  };
  const sent = serve({
    [me]: [
      Response.json(manager),
      Response.json({
        ...manager,
        permissions: [...manager.permissions, 'menus.read'],
        version: '2',
      }),
    ],
    [`GET /api/backoffice/stores/${chicago.id}/ordering`]: Response.json({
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
      readOnlyReason: null,
      etag: '"o-1"',
    }),
  });
  open('/manage/ordering');
  const prep = await screen.findByLabelText('Preparation time (minutes)');
  await user.clear(prep);
  await user.type(prep, '35');
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());

  expect(await screen.findByRole('link', { name: 'Menu' })).toBeVisible();
  await waitFor(() =>
    expect(sent.filter((request) => request.path.endsWith('/ordering')).length).toBe(2),
  );
  await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
  expect(prep).toBeInTheDocument();
  expect(prep).toHaveValue('35');
});

test('a member who is signed out elsewhere goes to the sign-in page', async () => {
  serve({
    [me]: [Response.json(owner), signedOutReply()],
    'GET /api/backoffice/notices/': Response.json({ items: [], unread: 0 }),
  });
  const { history } = open('/manage/');
  await waitFor(() => expect(live.doubt).toBeDefined(), { timeout: 10_000 });

  act(() => live.doubt?.());

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(live.doubt).toBeUndefined();
});

test('a half-filled form keeps what was typed when the member gets a second store', async () => {
  localStorage.clear();
  const user = userEvent.setup();
  const manager = {
    ...owner,
    permissions: ['stores.read', 'stores.hours.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  };
  serve({
    [me]: [
      Response.json(manager),
      Response.json({
        ...manager,
        stores: { allStores: false, storeIds: [chicago.id, austin.id], open: [austin, chicago] },
        version: '2',
      }),
    ],
    [`GET /api/backoffice/stores/${chicago.id}/ordering`]: () =>
      Response.json({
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
        readOnlyReason: null,
        etag: '"o-1"',
      }),
  });
  open('/manage/ordering');
  const minutes = await screen.findByLabelText('Preparation time (minutes)');
  await user.clear(minutes);
  await user.type(minutes, '45');
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());

  expect(await screen.findByRole('combobox', { name: 'Store' })).toHaveValue(chicago.id);
  expect(screen.getByLabelText('Preparation time (minutes)')).toHaveValue('45');
});

test('someone else signing in from another tab leaves nothing of the last person here', async () => {
  serve({
    [me]: [
      Response.json(owner),
      Response.json({ ...owner, membershipId: 'someone-else', displayName: 'Max Manager' }),
    ],
    'GET /api/backoffice/notices/': Response.json({ items: [], unread: 0 }),
    [security]: settings,
  });
  const { queryClient } = open('/manage/settings/security');
  const checkbox = await screen.findByRole('checkbox');
  await userEvent.click(checkbox);
  queryClient.setQueryData(['orders'], 'the orders Olive saw');
  await waitFor(() => expect(live.doubt).toBeDefined());

  act(() => live.doubt?.());

  expect(await screen.findByText('Max Manager')).toBeVisible();
  expect(queryClient.getQueryData(['orders'])).toBeUndefined();
  expect(await screen.findByRole('checkbox')).not.toBeChecked();
});
