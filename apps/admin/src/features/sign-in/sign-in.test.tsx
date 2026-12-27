import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test } from 'vitest';
import { vi } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

/** Answers the session check as signed out until `signIn` flips it to the given session. */
function sessionAfter() {
  let session: object | null = null;
  return {
    reply: () => (session ? Response.json(session) : new Response(null, { status: 401 })),
    signIn: (next: object) => (session = next),
  };
}

const signedOut = { 'GET /api/platform/auth/session': new Response(null, { status: 401 }) };
const tenants = { 'GET /api/platform/tenants': Response.json({ tenants: [] }) };

async function enterPassword(user: ReturnType<typeof userEvent.setup>) {
  await user.type(
    await screen.findByLabelText('Email', {}, { timeout: 10_000 }),
    'staff@demo.test',
  );
  await user.type(screen.getByLabelText('Password'), 'correct horse');
  await user.click(screen.getByRole('button', { name: 'Sign in' }));
}

test('an account with MFA is asked for a code, then lands on next', async () => {
  const user = userEvent.setup();
  const session = sessionAfter();
  const sent = serve({
    'GET /api/platform/auth/session': session.reply,
    'POST /api/platform/auth/sign-in': Response.json(
      { methods: ['authenticator', 'recoveryCode'] },
      { status: 202 },
    ),
    'POST /api/platform/auth/sign-in/second-factor': () => {
      session.signIn(fullSession);
      return Response.json({ mfaSetupRequired: false });
    },
    ...tenants,
  });
  const { router } = open('/sign-in?next=%2F');

  await enterPassword(user);
  await user.type(
    await screen.findByLabelText('Code from your authenticator app', {}, { timeout: 10_000 }),
    '123456',
  );
  await user.click(screen.getByRole('button', { name: 'Continue' }));

  await waitFor(() => expect(router.state.location.pathname).toBe('/'), { timeout: 10_000 });
  expect(sent.filter((request) => request.method === 'POST')).toEqual([
    {
      method: 'POST',
      path: '/api/platform/auth/sign-in',
      body: { email: 'staff@demo.test', password: 'correct horse' },
    },
    { method: 'POST', path: '/api/platform/auth/sign-in/second-factor', body: { code: '123456' } },
  ]);
});

test('a recovery code can be used instead', async () => {
  const user = userEvent.setup();
  const session = sessionAfter();
  const sent = serve({
    'GET /api/platform/auth/session': session.reply,
    'POST /api/platform/auth/sign-in': Response.json(
      { methods: ['authenticator', 'recoveryCode'] },
      { status: 202 },
    ),
    'POST /api/platform/auth/sign-in/second-factor': () => {
      session.signIn(fullSession);
      return Response.json({ mfaSetupRequired: false });
    },
    ...tenants,
  });
  open('/sign-in');

  await enterPassword(user);
  await user.click(await screen.findByRole('button', { name: 'Use a recovery code' }));
  await user.type(screen.getByLabelText('Recovery code'), 'abcd-efgh');
  await user.click(screen.getByRole('button', { name: 'Continue' }));

  await waitFor(() =>
    expect(sent.find((request) => request.path.endsWith('/second-factor'))).toEqual({
      method: 'POST',
      path: '/api/platform/auth/sign-in/second-factor',
      body: { recoveryCode: 'abcd-efgh' },
    }),
  );
});

test('an account without MFA goes to MFA setup', async () => {
  const user = userEvent.setup();
  const session = sessionAfter();
  serve({
    'GET /api/platform/auth/session': session.reply,
    'POST /api/platform/auth/sign-in': () => {
      session.signIn({ ...fullSession, mfaSetupRequired: true });
      return Response.json({ mfaSetupRequired: true });
    },
  });
  const { router } = open('/sign-in');

  await enterPassword(user);

  await waitFor(() => expect(router.state.location.pathname).toBe('/mfa-setup'), {
    timeout: 10_000,
  });
});

test('wrong details get one plain message and the form stays', async () => {
  const user = userEvent.setup();
  serve({ ...signedOut, 'POST /api/platform/auth/sign-in': problem(401, 'auth.sign_in_failed') });
  open('/sign-in');

  await enterPassword(user);

  expect(await screen.findByRole('alert')).toHaveTextContent('The email or password is incorrect.');
  expect(screen.getByLabelText('Email')).toHaveValue('staff@demo.test');
});

test('too many attempts says to wait', async () => {
  const user = userEvent.setup();
  serve({ ...signedOut, 'POST /api/platform/auth/sign-in': problem(429, 'request.rate_limited') });
  open('/sign-in');

  await enterPassword(user);

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'Too many attempts. Try again in a minute.',
  );
});

test('empty fields are caught before anything is sent', async () => {
  const user = userEvent.setup();
  const sent = serve(signedOut);
  open('/sign-in');

  await user.click(await screen.findByRole('button', { name: 'Sign in' }));

  expect(await screen.findByText('Enter your email address.')).toBeVisible();
  expect(screen.getByText('Enter your password.')).toBeVisible();
  expect(sent.filter((request) => request.method === 'POST')).toEqual([]);
});

test('the button is disabled while signing in, so a double click sends once', async () => {
  const user = userEvent.setup();
  let release: (response: Response) => void = () => undefined;
  const sent = serve({
    ...signedOut,
    'POST /api/platform/auth/sign-in': () =>
      new Promise<Response>((resolve) => (release = resolve)),
  });
  open('/sign-in');

  await user.type(await screen.findByLabelText('Email'), 'staff@demo.test');
  await user.type(screen.getByLabelText('Password'), 'pw');
  await user.dblClick(screen.getByRole('button', { name: 'Sign in' }));

  await waitFor(() =>
    expect(screen.getByRole('button', { name: 'Signing in…' })).toHaveAttribute(
      'aria-disabled',
      'true',
    ),
  );
  release(problem(401, 'auth.sign_in_failed'));
  expect(await screen.findByRole('alert')).toBeVisible();
  expect(sent.filter((request) => request.method === 'POST')).toHaveLength(1);
});

test('a signed-in visitor skips the page', async () => {
  serve({ 'GET /api/platform/auth/session': Response.json(fullSession), ...tenants });
  const { router } = open('/sign-in?next=%2F');

  await waitFor(() => expect(router.state.location.pathname).toBe('/'), { timeout: 10_000 });
});

test('a lost connection says so instead of doing nothing', async () => {
  const user = userEvent.setup();
  serve({
    ...signedOut,
    'POST /api/platform/auth/sign-in': () => {
      throw new TypeError('Failed to fetch');
    },
  });
  open('/sign-in');

  await enterPassword(user);

  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't reach the server.");
});

for (const next of ['https://evil.test/', '//evil.test']) {
  test(`a next of ${next} is ignored after signing in`, async () => {
    const user = userEvent.setup();
    const session = sessionAfter();
    serve({
      'GET /api/platform/auth/session': session.reply,
      'POST /api/platform/auth/sign-in': () => {
        session.signIn(fullSession);
        return Response.json({ mfaSetupRequired: false });
      },
      ...tenants,
    });
    const { router } = open(`/sign-in?next=${encodeURIComponent(next)}`);

    await enterPassword(user);

    await waitFor(() => expect(router.state.location.pathname).toBe('/'), { timeout: 10_000 });
    expect(router.state.location.href).toBe('/');
  });
}
