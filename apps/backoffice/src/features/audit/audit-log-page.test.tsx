import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const path = '/api/backoffice/audit';
const entry = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  tenantId: 't1',
  tenantName: null,
  at: '2026-12-01T09:00:00Z',
  actorType: 'staffMember',
  actorId: 'a1',
  actorName: 'Sam',
  supportSessionId: null,
  action: `store.${id}`,
  entityType: 'Store',
  entityKey: 'chicago',
  changes: null,
  reason: null,
  ipAddress: null,
  userAgent: null,
  traceId: null,
  ...extra,
});

test('the Owner reads the log, loads more and narrows it to one support session', async () => {
  const user = userEvent.setup();
  const urls: URL[] = [];
  const reply = (body: unknown) => (request: Request) => {
    urls.push(new URL(request.url));
    return Response.json(body);
  };
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: [
      reply({
        entries: [
          entry('renamed'),
          entry('allowed', {
            actorType: 'platformStaff',
            actorName: 'Pat Support',
            supportSessionId: 's1',
            action: 'support.changes_allowed',
            reason: 'The owner asked',
          }),
        ],
        nextCursor: 'c2',
      }),
      reply({ entries: [entry('created')], nextCursor: null }),
      reply({
        entries: [
          entry('allowed', {
            supportSessionId: 's1',
            actorType: 'platformStaff',
            actorName: 'Pat Support',
            action: 'support.changes_allowed',
          }),
        ],
        nextCursor: null,
      }),
    ],
  });
  open('/manage/audit');

  expect(await screen.findByRole('heading', { level: 1, name: 'Audit log' }, wait)).toBeVisible();
  expect(await screen.findByText('store.renamed', {}, wait)).toBeVisible();
  const session = screen.getByRole('region', { name: 'Support session by Pat Support' });
  expect(within(session).getByText('Reason: The owner asked')).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Load more' }));
  expect(await screen.findByText('store.created', {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument();
  expect(urls[1]!.searchParams.get('cursor')).toBe('c2');

  await user.click(within(session).getByRole('button', { name: 'Show only this session' }));
  expect(
    await screen.findByText('Showing one support session.', { exact: false }, wait),
  ).toBeVisible();
  expect(urls[2]!.searchParams.get('supportSessionId')).toBe('s1');
  expect(screen.getByRole('link', { name: 'Audit log' })).toBeVisible();

  await user.click(screen.getByRole('button', { name: 'Show everything' }));
  expect(await screen.findByText('store.created', {}, wait)).toBeVisible();
  expect(screen.getByRole('heading', { level: 1, name: 'Audit log' })).toHaveFocus();
  expect(
    screen.queryByText('Showing one support session.', { exact: false }),
  ).not.toBeInTheDocument();
});

test('filters go to the API', async () => {
  const user = userEvent.setup();
  const urls: URL[] = [];
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: (request: Request) => {
      urls.push(new URL(request.url));
      return Response.json({ entries: [], nextCursor: null });
    },
  });
  open('/manage/audit');
  expect(await screen.findByText('No entries match.', {}, wait)).toBeVisible();

  await user.type(screen.getByLabelText('Action'), 'support.');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  await vi.waitFor(() => expect(urls.at(-1)!.searchParams.get('action')).toBe('support.'));
  expect(screen.getByLabelText('Action')).toHaveValue('support.');
});

test('refused filters say to change them', async () => {
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: Response.json({ status: 400, code: 'request.invalid' }, { status: 400 }),
  });
  open('/manage/audit');

  expect(await screen.findByText(/weren.t accepted/, {}, wait)).toBeVisible();
});

test('a member without audit.read gets the refusal page and no menu entry', async () => {
  serve({ 'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['settings.read'] }) });
  open('/manage/audit');

  expect(
    await screen.findByRole('heading', { name: /don.t have access|not allowed|permission/i }, wait),
  ).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Audit log' })).not.toBeInTheDocument();
});

test('a failed load says so', async () => {
  serve({
    'GET /api/backoffice/me': Response.json(owner),
    [`GET ${path}`]: new Response(null, { status: 500 }),
  });
  open('/manage/audit');

  expect(await screen.findByText(/didn.t load/, {}, wait)).toBeVisible();
});
