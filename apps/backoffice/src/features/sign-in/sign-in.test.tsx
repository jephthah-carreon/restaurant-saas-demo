import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const me = 'GET /api/backoffice/me';
const signIn = 'POST /api/auth/sign-in';
const secondFactor = 'POST /api/auth/sign-in/second-factor';

async function enterPassword(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Email'), 'olive@demo.test');
  await user.type(screen.getByLabelText('Password'), 'correct horse');
  await user.click(screen.getByRole('button', { name: 'Sign in' }));
}

/** A browser that answers the passkey prompt with `get`. */
function stubPasskeys(get: () => Promise<unknown>) {
  vi.stubGlobal('PublicKeyCredential', {
    parseRequestOptionsFromJSON: (options: unknown) => ({ parsed: options }),
  });
  const asked = vi.fn(get);
  vi.stubGlobal('navigator', { ...navigator, credentials: { get: asked } });
  return asked;
}

test('a signed-out visitor signs in with a password and returns to where they were going', async () => {
  const user = userEvent.setup();
  const sent = serve({
    [me]: [signedOutReply(), Response.json(owner)],
    [signIn]: Response.json({ mfaSetupRequired: false }),
  });
  const { history } = open('/manage/orders/42?tab=items');

  await enterPassword(user);

  await waitFor(() => expect(history.location.href).toBe('/manage/orders/42?tab=items'));
  expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    email: 'olive@demo.test',
    password: 'correct horse',
  });
});

test('a next on another host is ignored', async () => {
  serve({ [me]: Response.json(owner) });
  const { history } = open('/manage/sign-in?next=%2F%2Fevil.example');

  await waitFor(() => expect(history.location.href).toBe('/manage/'));
});

test('a refused password shows the server’s sentence and keeps the form', async () => {
  const user = userEvent.setup();
  serve({
    [me]: signedOutReply(),
    [signIn]: problem(401, 'auth.sign_in_failed', {
      detail: 'The email or password is incorrect.',
    }),
  });
  open('/manage/sign-in');

  await enterPassword(user);

  expect(await screen.findByRole('alert')).toHaveTextContent('The email or password is incorrect.');
  expect(screen.getByLabelText('Email')).toHaveValue('olive@demo.test');
});

test('an account with MFA gives a code, or a recovery code', async () => {
  const user = userEvent.setup();
  const sent = serve({
    [me]: [signedOutReply(), Response.json(owner)],
    [signIn]: Response.json({ methods: ['authenticator', 'recoveryCode'] }, { status: 202 }),
    [secondFactor]: [
      problem(401, 'auth.second_factor_failed', { detail: 'The code is incorrect.' }),
      Response.json({ mfaSetupRequired: false }),
    ],
  });
  open('/manage/sign-in');

  await enterPassword(user);
  const code = await screen.findByLabelText('Code from your authenticator app');
  expect(code).toHaveFocus();
  await user.type(code, '000 000');
  await user.click(screen.getByRole('button', { name: 'Continue' }));
  expect(await screen.findByRole('alert')).toHaveTextContent('The code is incorrect.');
  await user.click(screen.getByRole('button', { name: 'Use a recovery code' }));
  await user.type(screen.getByLabelText('Recovery code'), 'ABCDE-12345');
  await user.click(screen.getByRole('button', { name: 'Continue' }));

  expect(await screen.findByRole('heading', { name: 'Harbor Grill' })).toBeVisible();
  expect(
    sent.filter(({ path }) => path.endsWith('/second-factor')).map(({ body }) => body),
  ).toEqual([{ code: '000000' }, { recoveryCode: 'ABCDE-12345' }]);
});

test('an account whose only second step is a passkey is asked for it, not for a code', async () => {
  const user = userEvent.setup();
  stubPasskeys(() => Promise.resolve(null));
  serve({
    [me]: signedOutReply(),
    [signIn]: Response.json({ methods: ['passkey'] }, { status: 202 }),
  });
  open('/manage/sign-in');

  await enterPassword(user);

  expect(await screen.findByText(/second step is a passkey/)).toBeVisible();
  expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Sign in with a passkey' })).toBeEnabled();
});

test('a passkey signs in without a password', async () => {
  const user = userEvent.setup();
  const asked = stubPasskeys(() => Promise.resolve({ toJSON: () => ({ id: 'key-1' }) }));
  const sent = serve({
    [me]: [signedOutReply(), Response.json(owner)],
    'POST /api/auth/passkey/options': Response.json({ challenge: 'abc' }),
    'POST /api/auth/passkey/sign-in': Response.json({ mfaSetupRequired: false }),
  });
  open('/manage/sign-in');

  await user.click(await screen.findByRole('button', { name: 'Sign in with a passkey' }));

  expect(await screen.findByRole('heading', { name: 'Harbor Grill' })).toBeVisible();
  expect(asked).toHaveBeenCalledWith({ publicKey: { parsed: { challenge: 'abc' } } });
  expect(sent.find(({ path }) => path.endsWith('/passkey/sign-in'))?.body).toEqual({
    credential: { id: 'key-1' },
  });
});

test('closing the passkey prompt says so and sends nothing', async () => {
  const user = userEvent.setup();
  stubPasskeys(() => Promise.reject(new DOMException('closed', 'NotAllowedError')));
  const sent = serve({
    [me]: signedOutReply(),
    'POST /api/auth/passkey/options': Response.json({ challenge: 'abc' }),
  });
  open('/manage/sign-in');

  await user.click(await screen.findByRole('button', { name: 'Sign in with a passkey' }));

  expect(await screen.findByRole('alert')).toHaveTextContent("The passkey wasn't used.");
  expect(sent.some(({ path }) => path.endsWith('/passkey/sign-in'))).toBe(false);
  expect(screen.getByRole('button', { name: 'Sign in with a passkey' })).toBeEnabled();
});

test('the next attempt, by password or passkey, takes the passkey message down', async () => {
  const user = userEvent.setup();
  let answer: (key: null) => void = () => {};
  const asked = stubPasskeys(() => new Promise((resolve) => (answer = resolve)));
  serve({
    [me]: signedOutReply(),
    'POST /api/auth/passkey/options': Response.json({ challenge: 'abc' }),
    [signIn]: problem(401, 'auth.sign_in_failed', {
      detail: 'The email or password is incorrect.',
    }),
  });
  open('/manage/sign-in');
  const passkey = await screen.findByRole('button', { name: 'Sign in with a passkey' });
  const closePrompt = async () => {
    await waitFor(() => expect(asked).toHaveBeenCalled());
    asked.mockClear();
    answer(null);
    expect(await screen.findByRole('alert')).toHaveTextContent("The passkey wasn't used.");
  };
  await user.click(passkey);
  await closePrompt();

  await user.click(passkey);
  expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  await closePrompt();

  await enterPassword(user);
  expect(await screen.findByText('The email or password is incorrect.')).toBeVisible();
  expect(screen.getAllByRole('alert')).toHaveLength(1);
});

test('closing the passkey prompt during the second step starts the sign-in over', async () => {
  const user = userEvent.setup();
  stubPasskeys(() => Promise.resolve(null));
  serve({
    [me]: signedOutReply(),
    [signIn]: Response.json({ methods: ['authenticator', 'passkey'] }, { status: 202 }),
    'POST /api/auth/passkey/options': Response.json({ challenge: 'abc' }),
  });
  open('/manage/sign-in');
  await enterPassword(user);
  await screen.findByLabelText('Code from your authenticator app');

  await user.click(screen.getByRole('button', { name: 'Sign in with a passkey' }));

  expect(await screen.findByLabelText('Password')).toBeVisible();
  expect(screen.getByRole('alert')).toHaveTextContent("The passkey wasn't used.");
  expect(screen.queryByLabelText('Code from your authenticator app')).not.toBeInTheDocument();
});

test('the second step can be started again from the password', async () => {
  const user = userEvent.setup();
  serve({
    [me]: signedOutReply(),
    [signIn]: Response.json({ methods: ['authenticator'] }, { status: 202 }),
  });
  open('/manage/sign-in');
  await enterPassword(user);

  await user.click(await screen.findByRole('button', { name: 'Start again' }));

  expect(screen.getByLabelText('Email')).toHaveFocus();
});

test('a passkey-only account in a browser without passkeys is told to use another one', async () => {
  const user = userEvent.setup();
  serve({
    [me]: signedOutReply(),
    [signIn]: Response.json({ methods: ['passkey'] }, { status: 202 }),
  });
  open('/manage/sign-in');
  await enterPassword(user);

  expect(await screen.findByText(/This browser can't use passkeys/)).toHaveFocus();
});

test('a browser without passkeys has no passkey button', async () => {
  serve({ [me]: signedOutReply() });
  open('/manage/sign-in');

  expect(await screen.findByLabelText('Email')).toBeVisible();
  expect(screen.queryByRole('button', { name: /passkey/ })).not.toBeInTheDocument();
});

test('a member who must set MFA up is told so and can sign out', async () => {
  const user = userEvent.setup();
  serve({
    [me]: problem(403, 'auth.mfa_setup_required'),
    'POST /api/auth/sign-out': new Response(null, { status: 204 }),
  });
  const { history } = open('/manage/');

  expect(await screen.findByRole('heading', { name: 'Set up a second step' })).toBeVisible();
  expect(history.location.href).toBe('/manage/mfa-setup?next=%2F');
  await user.click(screen.getByRole('button', { name: 'Sign out' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
});
