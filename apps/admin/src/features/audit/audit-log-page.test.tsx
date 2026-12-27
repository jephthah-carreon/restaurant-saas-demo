import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { fullSession, open, serve } from '../../test/serve';

const wait = { timeout: 10_000 };
const entry = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  tenantId: 't1',
  tenantName: 'Harbor Grill',
  at: '2026-12-01T09:00:00Z',
  actorType: 'staffMember',
  actorId: 'a1',
  actorName: 'Sam',
  supportSessionId: null,
  action: `store.${id}`,
  entityType: null,
  entityKey: null,
  changes: null,
  reason: null,
  ipAddress: '203.0.113.9',
  userAgent: 'Firefox',
  traceId: null,
  ...extra,
});
const session = { 'GET /api/platform/auth/session': Response.json(fullSession) };

test('staff see every tenant with client details and filter by tenant', async () => {
  const user = userEvent.setup();
  const urls: URL[] = [];
  serve({
    ...session,
    'GET /api/platform/audit': (request: Request) => {
      urls.push(new URL(request.url));
      return Response.json({ entries: [entry('renamed')], nextCursor: null });
    },
  });
  open('/audit');

  expect(await screen.findByText('store.renamed', {}, wait)).toBeVisible();
  expect(screen.getByText(/Harbor Grill, from 203.0.113.9/)).toBeVisible();
  await user.type(screen.getByLabelText('Tenant'), 'Platform');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  await vi.waitFor(() => expect(urls.at(-1)!.searchParams.get('tenant')).toBe('platform'));
  expect(screen.getByRole('button', { name: 'Filter' })).toHaveFocus();
  expect(screen.getByRole('link', { name: 'Audit log' })).toBeVisible();
});

test('verifying reports every chain whole, or each broken one', async () => {
  const user = userEvent.setup();
  serve({
    ...session,
    'GET /api/platform/audit': Response.json({ entries: [], nextCursor: null }),
    'POST /api/platform/audit/verify': [
      Response.json({ checkedAt: '2026-12-01T09:00:00Z', breaks: [] }),
      Response.json({
        checkedAt: '2026-12-01T09:01:00Z',
        breaks: [{ tenantId: 't1', seq: 2, problem: 'hash mismatch' }],
      }),
    ],
  });
  open('/audit');

  await user.click(await screen.findByRole('button', { name: 'Verify every chain now' }, wait));
  expect(
    await screen.findByText(/^Every audit chain in the main database checks out\./, {}, wait),
  ).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Verify every chain now' }));
  expect(await screen.findByRole('alert', {}, wait)).toHaveTextContent(
    '1 chain is broken: t1 at entry 2 (hash mismatch)',
  );
});

test('a demo admin can read but not verify, and sees support sessions grouped', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
    'GET /api/platform/audit': Response.json({
      entries: [
        entry('one', {
          supportSessionId: 's1',
          actorType: 'platformStaff',
          actorName: 'Demo admin #1234',
          ipAddress: null,
        }),
        entry('two', {
          supportSessionId: 's1',
          actorType: 'platformStaff',
          actorName: 'Demo admin #1234',
          ipAddress: null,
        }),
      ],
      nextCursor: null,
    }),
  });
  open('/audit');

  const group = await screen.findByRole(
    'region',
    { name: 'Support session by Demo admin #1234' },
    wait,
  );
  expect(within(group).getAllByRole('listitem')).toHaveLength(2);
  expect(screen.queryByRole('button', { name: 'Verify every chain now' })).not.toBeInTheDocument();
});

test('a tenant that is neither an id nor platform is refused before it is sent', async () => {
  const user = userEvent.setup();
  const urls: URL[] = [];
  serve({
    ...session,
    'GET /api/platform/audit': (request: Request) => {
      urls.push(new URL(request.url));
      return Response.json({ entries: [], nextCursor: null });
    },
  });
  open('/audit');
  await screen.findByText('No entries match.', {}, wait);

  await user.type(screen.getByLabelText('Tenant'), 'harbor');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  expect(screen.getByText('Give a tenant id, or platform for platform-only events.')).toBeVisible();
  await vi.waitFor(() => expect(screen.getByLabelText('Tenant')).toHaveFocus());
  expect(urls).toHaveLength(1);
});

test('a failed load says so', async () => {
  serve({ ...session, 'GET /api/platform/audit': new Response(null, { status: 500 }) });
  open('/audit');

  expect(await screen.findByText(/didn.t load/, {}, wait)).toBeVisible();
});
