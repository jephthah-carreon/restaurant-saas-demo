import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

const wait = { timeout: 10_000 };
const path = '/api/backoffice/notices';

function notice(overrides: Record<string, unknown> = {}) {
  return {
    id: '0b0f7c1e-0000-4000-8000-0000000000c1',
    kind: 'support_session_ended',
    adminName: 'Avery Staff',
    reason: 'Ticket 4821: menu prices',
    startedAt: '2026-12-22T10:00:00Z',
    endedAt: '2026-12-22T10:20:00Z',
    endedBy: 'manual',
    changesAllowed: true,
    read: false,
    changes: [
      {
        at: '2026-12-22T10:15:00Z',
        action: 'device.renamed',
        entityType: 'Device',
        entityKey: '42',
        reason: null,
      },
      {
        at: '2026-12-22T10:05:00Z',
        action: 'support.changes_allowed',
        entityType: 'SupportSession',
        entityKey: 'abc',
        reason: 'Fix a device name',
      },
    ],
    ...overrides,
  };
}

test('the Owner sees each support session, what it did, and how many notices are new', async () => {
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json({
      notices: [
        notice(),
        notice({
          id: '0b0f7c1e-0000-4000-8000-0000000000c2',
          adminName: 'Blake Staff',
          endedBy: 'idle',
          changesAllowed: false,
          read: true,
          changes: [],
        }),
      ],
    }),
  });
  open('/manage/notices');

  expect(await screen.findByRole('heading', { level: 1, name: 'Notices' }, wait)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Notices (1 new)' })).toBeVisible();
  const list = screen.getByRole('list', { name: 'Notices' });
  const [first, second] = [...list.children] as HTMLElement[];
  expect(
    within(first!).getByRole('heading', { name: 'New: Support session by Avery Staff' }),
  ).toBeVisible();
  expect(first).toHaveTextContent('Reason: Ticket 4821: menu prices');
  expect(first).toHaveTextContent('Ended by the platform. Changes were allowed.');
  const did = within(first!).getByRole('list', { name: "What Avery Staff's session did" });
  expect(within(did).getAllByRole('listitem')[0]).toHaveTextContent('device.renamed (Device 42)');
  expect(within(did).getAllByRole('listitem')[1]).toHaveTextContent('reason: Fix a device name');
  expect(second).toHaveTextContent('Ended after 15 minutes without use. It could only look.');
  expect(second).toHaveTextContent('It recorded nothing else.');
  expect(within(second!).queryByRole('button')).toBeNull();
});

test('dismissing a notice marks it read and updates the count', async () => {
  const user = userEvent.setup();
  const sent = serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: [
      Response.json({ notices: [notice()] }),
      Response.json({ notices: [notice({ read: true })] }),
    ],
    [`POST ${path}/0b0f7c1e-0000-4000-8000-0000000000c1/read`]: new Response(null, { status: 204 }),
  });
  open('/manage/notices');

  await user.click(
    await screen.findByRole('button', { name: 'Dismiss the notice about Avery Staff' }, wait),
  );

  expect(await screen.findByText('Dismissed the notice about Avery Staff.')).toHaveFocus();
  await waitFor(() => expect(screen.getByRole('link', { name: 'Notices' })).toBeVisible());
  expect(screen.queryByRole('button', { name: /Dismiss/ })).toBeNull();
  expect(
    sent.filter(({ method }) => method === 'POST').map(({ path: sentPath }) => sentPath),
  ).toContain(`${path}/0b0f7c1e-0000-4000-8000-0000000000c1/read`);
});

test('a refused dismissal says why and keeps the notice', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json({ notices: [notice()] }),
    [`POST ${path}/0b0f7c1e-0000-4000-8000-0000000000c1/read`]: problem(404, 'request.not_found', {
      detail: 'No notice has this id.',
    }),
  });
  open('/manage/notices');

  await user.click(await screen.findByRole('button', { name: /Dismiss/ }, wait));

  expect(await screen.findByRole('alert')).toHaveTextContent('No notice has this id.');
  expect(screen.getByRole('button', { name: /Dismiss/ })).toBeVisible();
});

test('no notices yet says so', async () => {
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json({ notices: [] }),
  });
  open('/manage/notices');

  expect(await screen.findByText('No support sessions so far.', {}, wait)).toBeVisible();
});

test('a member without audit.read gets no notices link and no page', async () => {
  serve({
    'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['settings.read'] }),
  });
  open('/manage/notices');

  expect(await screen.findByText(/audit\.read/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('link', { name: /^Notices/ })).toBeNull();
});

test('an ended session on dismiss goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/backoffice/me': [Response.json(owner), signedOutReply()],
    [`GET ${path}`]: Response.json({ notices: [notice()] }),
    [`POST ${path}/0b0f7c1e-0000-4000-8000-0000000000c1/read`]: signedOutReply(),
  });
  open('/manage/notices');

  await user.click(await screen.findByRole('button', { name: /Dismiss/ }, wait));

  expect(await screen.findByLabelText('Email', {}, wait)).toBeVisible();
});

test('a session that did more than the notice lists says so', async () => {
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json({ notices: [notice({ moreChanges: true })] }),
  });
  open('/manage/notices');

  expect(
    await screen.findByText('It did more than this. The audit log has every entry.', {}, wait),
  ).toBeVisible();
});

test.each(['notices', 'audit'])('a member of some stores is not offered %s', async (page) => {
  const requests = serve({
    'GET /api/backoffice/me': Response.json({
      ...owner,
      stores: { ...owner.stores, allStores: false },
    }),
  });
  open(`/manage/${page}`);

  expect(
    await screen.findByRole('heading', { name: "You don't have access to this page" }, wait),
  ).toBeVisible();
  expect(screen.queryByRole('link', { name: /Notices|Audit log/ })).toBeNull();
  expect(JSON.stringify(requests)).not.toContain('/notices');
});
