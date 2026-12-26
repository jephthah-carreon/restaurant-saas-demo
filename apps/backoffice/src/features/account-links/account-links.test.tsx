import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const me = 'GET /api/backoffice/me';
const lookup = 'POST /api/auth/invites/lookup';
const accept = 'POST /api/auth/invites/accept';
const confirm = 'POST /api/auth/password-reset/confirm';
const invite = {
  email: 'casey@example.test',
  displayName: 'Casey',
  expiresAt: '2027-01-02T00:00:00Z',
  accountExists: false,
};
const done = () => new Response(null, { status: 204 });

test('someone new accepts an invite by choosing a password, then signs in', async () => {
  const user = userEvent.setup();
  const sent = serve({ [lookup]: Response.json(invite), [accept]: done, [me]: signedOutReply() });
  const { history } = open('/manage/accept-invite#token=abc-123');

  const password = await screen.findByLabelText('New password');
  expect(screen.getByLabelText('Email')).toHaveValue('casey@example.test');
  await user.type(password, 'Harbor-2026');
  await user.click(screen.getByRole('button', { name: 'Join' }));
  await user.click(await screen.findByRole('link', { name: 'Go to sign in' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(sent.filter(({ method }) => method === 'POST').map(({ body }) => body)).toEqual([
    { token: 'abc-123' },
    { token: 'abc-123', password: 'Harbor-2026' },
  ]);
});

test('someone with an account is asked for its password, and a wrong one can be corrected', async () => {
  const user = userEvent.setup();
  serve({
    [me]: signedOutReply(),
    [lookup]: Response.json({ ...invite, accountExists: true }),
    [accept]: [
      problem(401, 'auth.sign_in_failed', {
        detail: "That isn't the password for this email's account.",
      }),
      done,
    ],
  });
  open('/manage/accept-invite#token=abc');

  await user.type(await screen.findByLabelText('Password'), 'wrong');
  await user.click(screen.getByRole('button', { name: 'Join' }));
  expect(await screen.findByRole('alert')).toHaveTextContent("That isn't the password");
  await user.click(screen.getByRole('button', { name: 'Join' }));

  expect(await screen.findByRole('heading', { name: "You've joined" })).toBeVisible();
});

test('an invite that can no longer be used says so', async () => {
  serve({
    [me]: signedOutReply(),
    [lookup]: problem(400, 'invite.invalid', {
      detail: "This invite link can't be used. Ask for a new invite.",
    }),
  });
  open('/manage/accept-invite#token=old');

  expect(await screen.findByRole('alert')).toHaveTextContent('Ask for a new invite.');
  expect(screen.queryByRole('button', { name: 'Join' })).toBeNull();
});

test('a reset link sets a new password, and the password rules show under the field', async () => {
  const user = userEvent.setup();
  const sent = serve({
    [confirm]: [
      problem(400, 'validation.failed', {
        errors: { NewPassword: ['Passwords must be at least 8 characters.'] },
      }),
      done,
    ],
  });
  open('/manage/reset-password#token=r-1');

  const password = await screen.findByLabelText('New password');
  await user.type(password, 'short');
  await user.click(screen.getByRole('button', { name: 'Set new password' }));
  await waitFor(() =>
    expect(password).toHaveAccessibleDescription(/must be at least 8 characters/),
  );
  expect(password).toHaveFocus();
  expect(screen.getByText(/must be at least 8 characters/).parentElement).toHaveAttribute(
    'aria-live',
    'polite',
  );
  await user.type(password, 'er-Harbor1');
  await user.click(screen.getByRole('button', { name: 'Set new password' }));

  expect(await screen.findByRole('heading', { name: 'Your password is changed' })).toBeVisible();
  expect(
    screen.getByText(/If your account has MFA and wrong passwords locked it, wait 15 minutes/),
  ).toBeVisible();
  expect(sent.at(-1)?.body).toEqual({ token: 'r-1', newPassword: 'shorter-Harbor1' });
});

test('a newer link opened in the same tab takes over', async () => {
  const user = userEvent.setup();
  const sent = serve({
    [me]: signedOutReply(),
    [lookup]: [
      problem(400, 'invite.invalid', { detail: "This invite link can't be used." }),
      Response.json(invite),
    ],
    [accept]: done,
  });
  const { history } = open('/manage/accept-invite#token=old');
  await screen.findByRole('alert');

  act(() => history.push('/manage/accept-invite#token=new'));
  await user.type(await screen.findByLabelText('New password'), 'Harbor-2026');
  await user.click(screen.getByRole('button', { name: 'Join' }));

  expect(await screen.findByRole('heading', { name: "You've joined" })).toBeVisible();
  expect(sent.at(-1)?.body).toEqual({ token: 'new', password: 'Harbor-2026' });
});

test('someone signed in signs out before they accept an invite', async () => {
  const user = userEvent.setup();
  serve({
    [me]: [Response.json(owner), signedOutReply()],
    [lookup]: Response.json(invite),
    'POST /api/auth/sign-out': done,
  });
  open('/manage/accept-invite#token=abc');

  expect(await screen.findByText(/signed in as Olive Owner/)).toBeVisible();
  expect(screen.queryByLabelText('New password')).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Sign out' }));

  expect(await screen.findByLabelText('New password')).toBeVisible();
  expect(screen.getByText(/Choose a password to join/)).toHaveFocus();
});

test('an invite that can no longer be used says so before anyone signs out for it', async () => {
  serve({
    [me]: Response.json(owner),
    [lookup]: problem(400, 'invite.invalid', { detail: "This invite link can't be used." }),
  });
  open('/manage/accept-invite#token=old');

  expect(await screen.findByRole('alert')).toHaveTextContent("can't be used");
  expect(screen.queryByRole('button', { name: 'Sign out' })).toBeNull();
});

test('a session that outlives the sign-out, or a sign-out that fails, asks again', async () => {
  const user = userEvent.setup();
  serve({
    [me]: [problem(403, 'auth.mfa_setup_required'), Response.json(owner)],
    [lookup]: Response.json(invite),
    'POST /api/auth/sign-out': [() => new Response(null, { status: 503 }), done],
  });
  open('/manage/accept-invite#token=abc');

  await user.click(await screen.findByRole('button', { name: 'Sign out' }));
  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't sign out");
  await user.click(screen.getByRole('button', { name: 'Sign out' }));

  expect(await screen.findByText(/signed in as Olive Owner/)).toHaveFocus();
});

test('the form waits until the sign-out is known to have worked', async () => {
  const user = userEvent.setup();
  let answer: (reply: Response) => void = () => undefined;
  serve({
    [me]: [
      problem(403, 'auth.mfa_setup_required'),
      () => new Promise<Response>((resolve) => (answer = resolve)),
    ],
    [lookup]: Response.json(invite),
    'POST /api/auth/sign-out': done,
  });
  open('/manage/accept-invite#token=abc');

  await user.click(await screen.findByRole('button', { name: 'Sign out' }));
  expect(await screen.findByText('Signing out…')).toBeVisible();
  expect(screen.queryByLabelText('New password')).toBeNull();
  answer(signedOutReply());

  expect(await screen.findByText(/Choose a password to join/)).toHaveFocus();
});

test('a sign-out that fails after the session has ended still moves on to the form', async () => {
  const user = userEvent.setup();
  serve({
    [me]: [Response.json(owner), signedOutReply()],
    [lookup]: Response.json(invite),
    'POST /api/auth/sign-out': () => new Response(null, { status: 503 }),
  });
  open('/manage/accept-invite#token=abc');

  await user.click(await screen.findByRole('button', { name: 'Sign out' }));

  expect(await screen.findByText(/Choose a password to join/)).toHaveFocus();
});

test.each(['/manage/reset-password', '/manage/accept-invite'])(
  '%s without its token asks for the link again',
  async (path) => {
    const sent = serve({ [me]: signedOutReply() });
    open(path);

    expect(await screen.findByText(/This link is incomplete/)).toBeVisible();
    expect(sent.filter(({ method }) => method === 'POST')).toEqual([]);
  },
);

test('asking for a reset link gives the same answer for every address', async () => {
  const user = userEvent.setup();
  const sent = serve({
    [me]: signedOutReply(),
    'POST /api/auth/password-reset': () => new Response(null, { status: 202 }),
  });
  open('/manage/sign-in');

  await user.click(await screen.findByRole('link', { name: 'Forgot your password?' }));
  await screen.findByRole('heading', { name: 'Forgot your password?' });
  await user.type(screen.getByLabelText('Email'), 'casey@example.test');
  await user.click(screen.getByRole('button', { name: 'Email me a link' }));

  expect(await screen.findByText(/If that address has an account/)).toHaveFocus();
  expect(sent.at(-1)?.body).toEqual({ email: 'casey@example.test' });
});
