import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { open, owner, problem, serve } from '../../test/serve';

const wait = { timeout: 10_000 };
const supportMe = {
  ...owner,
  membershipId: '00000000-0000-0000-0000-000000000000',
  displayName: 'Support: Avery Staff (platform staff)',
  role: { id: '00000000-0000-0000-0000-000000000000', name: 'Platform Support' },
  support: {
    sessionId: '0b0f7c1e-0000-4000-8000-0000000000aa',
    adminName: 'Avery Staff',
    endsAt: '2026-12-22T18:00:00Z',
    readOnly: true,
    adminUrl: 'https://admin.demo.localhost/support?session=0b0f7c1e-0000-4000-8000-0000000000aa',
  },
};

test('the support link signs in once and opens the home page as platform support', async () => {
  const sent = serve({
    'POST /api/auth/support': new Response(null, { status: 204 }),
    'GET /api/backoffice/me': Response.json(supportMe),
  });
  const { history } = open('/manage/support#code=abc123');

  expect(await screen.findByText('Support: Avery Staff (platform staff)', {}, wait)).toBeVisible();
  expect(screen.getByText('Platform Support')).toBeVisible();
  await waitFor(() => expect(history.location.pathname).toBe('/manage/'));
  expect(history.location.hash).toBe('');
  const exchanges = sent.filter(({ path }) => path === '/api/auth/support');
  expect(exchanges).toHaveLength(1);
  expect(exchanges[0]?.body).toEqual({ code: 'abc123' });
});

test('a used or expired link says what to do and leaves no code in the address', async () => {
  serve({
    'POST /api/auth/support': problem(400, 'support.handoff_invalid', {
      detail:
        'This link has expired or was already used. Open the back office again from the admin app.',
    }),
  });
  const { history } = open('/manage/support#code=used');

  expect(
    await screen.findByText(/This link has expired or was already used/, {}, wait),
  ).toBeVisible();
  expect(history.location.hash).toBe('');
});

test('a link without a code sends nothing', async () => {
  const sent = serve({});
  open('/manage/support');

  expect(
    await screen.findByText(/This link has expired or was already used/, {}, wait),
  ).toBeVisible();
  expect(sent.filter(({ path }) => path === '/api/auth/support')).toHaveLength(0);
});
