import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const me = { 'GET /api/backoffice/me': Response.json(owner) };
const mfa = {
  'GET /api/auth/mfa': Response.json({
    authenticator: false,
    recoveryCodesLeft: 0,
    passkeys: [],
    requiredByTenant: false,
  }),
};
const times = {
  signedInAt: '2026-12-01T09:00:00Z',
  lastActiveAt: '2026-12-01T10:00:00Z',
  expiresAt: '2026-12-08T09:00:00Z',
};
const here = { id: 's-1', device: 'Chrome on Windows', isCurrent: true, ...times };
const phone = { id: 's-2', device: 'Safari on iPhone', isCurrent: false, ...times };
const list = 'GET /api/auth/sessions';

const section = async () => within(await screen.findByRole('region', { name: 'Your sessions' }));

test.each([
  ['another session', new Response(null, { status: 204 })],
  ['a session that had already ended', problem(404, 'not_found')],
])('%s is signed out; this one has no button', async (_, reply) => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...mfa,
    [list]: [Response.json({ sessions: [here, phone] }), Response.json({ sessions: [here] })],
    'DELETE /api/auth/sessions/s-2': reply,
  });
  open('/manage/account');
  const sessions = await section();
  expect(sessions.getByText('Chrome on Windows (this session)')).toBeVisible();
  expect(sessions.queryByRole('button', { name: /Chrome/ })).not.toBeInTheDocument();

  await user.click(sessions.getByRole('button', { name: /Sign out Safari on iPhone/ }));

  expect(await sessions.findByText('Signed out Safari on iPhone.')).toHaveFocus();
  await waitFor(() => expect(sessions.queryByText('Safari on iPhone')).not.toBeInTheDocument());
});

test('everything else is signed out at once; a refusal is shown', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...mfa,
    [list]: Response.json({ sessions: [here, phone] }),
    'POST /api/auth/sessions/sign-out-others': [
      problem(409, 'conflict', { detail: 'Your account changed. Try again.' }),
      new Response(null, { status: 204 }),
    ],
  });
  open('/manage/account');
  const sessions = await section();
  const button = sessions.getByRole('button', { name: 'Sign out everywhere else' });

  await user.click(button);
  expect(await sessions.findByRole('alert')).toHaveTextContent('Your account changed. Try again.');
  await waitFor(() => expect(button).not.toHaveAttribute('aria-disabled', 'true'));
  await user.click(button);

  expect(await sessions.findByText('Signed out everywhere else.')).toBeVisible();
  expect(sessions.queryByRole('alert')).not.toBeInTheDocument();
});

test('a write from an ended session goes to sign-in and comes back here after', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...mfa,
    [list]: Response.json({ sessions: [here, phone] }),
    'DELETE /api/auth/sessions/s-2': signedOutReply(),
  });
  const { history } = open('/manage/account');
  const sessions = await section();

  await user.click(sessions.getByRole('button', { name: /Sign out Safari on iPhone/ }));

  await waitFor(() => expect(history.location.href).toBe('/manage/sign-in?next=%2Faccount'));
});
