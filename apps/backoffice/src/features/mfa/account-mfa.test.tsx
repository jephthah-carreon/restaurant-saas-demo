import { screen, waitFor, within } from '@testing-library/react';
import { createBrowserHistory } from '@tanstack/react-router';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { sessionKey } from '../../shared/session';
import { open, owner, problem, serve, signedOutReply } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const me = { 'GET /api/backoffice/me': Response.json(owner) };
const status = {
  authenticator: false,
  recoveryCodesLeft: 0,
  passkeys: [] as { id: string; name: string; createdAt: string }[],
  requiredByTenant: false,
};
const laptop = { id: 'key-1', name: 'Work laptop', createdAt: '2026-12-01T09:00:00Z' };
const get = 'GET /api/auth/mfa';
const sessions = { 'GET /api/auth/sessions': Response.json({ sessions: [] }) };

const section = async () =>
  within(await screen.findByRole('region', { name: 'Second sign-in step' }));

/** A browser that answers the "create a passkey" prompt with `create`. */
function stubPasskeys(create: () => Promise<unknown>) {
  vi.stubGlobal('PublicKeyCredential', {
    parseRequestOptionsFromJSON: () => ({}),
    parseCreationOptionsFromJSON: (options: unknown) => ({ parsed: options }),
  });
  const asked = vi.fn(create);
  vi.stubGlobal('navigator', { ...navigator, credentials: { create: asked } });
  return asked;
}

test('an authenticator app is set up with a code, and its recovery codes stay until they are saved', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json(status),
      Response.json(status),
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 10 }),
    ],
    'POST /api/auth/mfa/authenticator/setup': Response.json({
      sharedKey: 'abcd efgh',
      authenticatorUri: 'otpauth://totp/Demo:olive',
    }),
    'POST /api/auth/mfa/authenticator/confirm': [
      problem(400, 'mfa.code_invalid', { detail: "The code doesn't match." }),
      Response.json({ recoveryCodes: ['aaaa-bbbb', 'cccc-dddd'] }),
    ],
  });
  open('/manage/account');
  const mfa = await section();
  expect(mfa.getByText('Your account is protected by your password only.')).toBeVisible();
  expect(mfa.queryByRole('button', { name: 'Get new recovery codes' })).not.toBeInTheDocument();

  await user.click(mfa.getByRole('button', { name: 'Set up an authenticator app' }));
  expect(await mfa.findByRole('definition')).toHaveTextContent('abcd efgh');
  const code = mfa.getByLabelText('Code from the app');
  expect(await screen.findByText(/^Add this key/)).toHaveFocus();
  await user.type(code, '12');
  await user.click(mfa.getByRole('button', { name: 'Turn on the authenticator app' }));
  expect(await mfa.findByText('Enter the 6 digits the app shows.')).toBeVisible();
  await user.type(code, '3456');
  await user.click(mfa.getByRole('button', { name: 'Turn on the authenticator app' }));
  expect(await mfa.findByRole('alert')).toHaveTextContent("The code doesn't match.");
  await user.click(mfa.getByRole('button', { name: 'Turn on the authenticator app' }));

  expect(await mfa.findByRole('list', { name: 'Recovery codes' })).toHaveTextContent(
    'aaaa-bbbbcccc-dddd',
  );
  await waitFor(() => expect(sent.filter(({ path }) => path === '/api/auth/mfa')).toHaveLength(3));
  expect(mfa.getByRole('list', { name: 'Recovery codes' })).toBeVisible();
  await user.click(mfa.getByRole('button', { name: "I've saved them" }));

  expect(mfa.getByText('The authenticator app is on.')).toHaveFocus();
  expect(mfa.getByText('10 left')).toBeVisible();
  expect(mfa.queryByText('aaaa-bbbb')).not.toBeInTheDocument();
  expect(sent.filter(({ path }) => path.endsWith('/confirm')).map(({ body }) => body)).toEqual([
    { code: '123456' },
    { code: '123456' },
  ]);
});

test('turning the last method off is confirmed first, and a refusal says why', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 8 }),
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 8 }),
      Response.json(status),
    ],
    'DELETE /api/auth/mfa/authenticator': [
      problem(409, 'mfa.required_by_tenant', { detail: 'This restaurant requires MFA.' }),
      new Response(null, { status: 204 }),
    ],
  });
  open('/manage/account');
  const mfa = await section();
  const turnOff = () => mfa.getByRole('button', { name: 'Turn off the authenticator app' });
  const inDialog = async (name: string) =>
    user.click(within(await screen.findByRole('dialog')).getByRole('button', { name }));

  await user.click(turnOff());
  await inDialog('Cancel');
  expect(sent.some(({ method }) => method === 'DELETE')).toBe(false);

  await user.click(turnOff());
  await inDialog('Turn off the authenticator app');
  expect(await mfa.findByRole('alert')).toHaveTextContent('This restaurant requires MFA.');

  await user.click(turnOff());
  await inDialog('Turn off the authenticator app');
  expect(await mfa.findByText('The authenticator app is off.')).toHaveFocus();
  expect(await mfa.findByRole('button', { name: 'Set up an authenticator app' })).toBeVisible();
});

test('a passkey is added with its name; one already on the device says so', async () => {
  const user = userEvent.setup();
  const asked = stubPasskeys(() => Promise.resolve({ toJSON: () => ({ id: 'key-1' }) }));
  asked.mockRejectedValueOnce(new DOMException('exists', 'InvalidStateError'));
  const sent = serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 8 }),
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 8, passkeys: [laptop] }),
    ],
    'POST /api/auth/mfa/passkeys/options': Response.json({ challenge: 'abc' }),
    'POST /api/auth/mfa/passkeys': Response.json({ passkey: laptop, recoveryCodes: [] }),
  });
  open('/manage/account');
  const mfa = await section();

  await user.type(mfa.getByLabelText('Passkey name'), 'Work laptop');
  await user.click(mfa.getByRole('button', { name: 'Add a passkey' }));
  expect(await mfa.findByRole('alert')).toHaveTextContent(
    'This device already has a passkey for your account.',
  );
  await user.click(mfa.getByRole('button', { name: 'Add a passkey' }));

  expect(await mfa.findByRole('button', { name: 'Remove passkey Work laptop' })).toBeVisible();
  expect(asked).toHaveBeenLastCalledWith({ publicKey: { parsed: { challenge: 'abc' } } });
  expect(sent.find(({ path }) => path === '/api/auth/mfa/passkeys')?.body).toEqual({
    credential: { id: 'key-1' },
    name: 'Work laptop',
  });
  expect(mfa.queryByRole('list', { name: 'Recovery codes' })).not.toBeInTheDocument();
});

test('a passkey is removed by its own id after confirming', async () => {
  const user = userEvent.setup();
  const phone = { ...laptop, id: 'key-2', name: 'Phone' };
  const sent = serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json({ ...status, passkeys: [laptop, phone] }),
      Response.json({ ...status, passkeys: [laptop] }),
    ],
    'DELETE /api/auth/mfa/passkeys/key-2': new Response(null, { status: 204 }),
  });
  open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Remove passkey Phone' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Remove Phone?' }));
  await user.click(dialog.getByRole('button', { name: 'Remove' }));

  expect(await mfa.findByText('Removed Phone.')).toHaveFocus();
  await waitFor(() =>
    expect(mfa.queryByRole('button', { name: 'Remove passkey Phone' })).not.toBeInTheDocument(),
  );
  expect(sent.filter(({ method }) => method === 'DELETE')).toHaveLength(1);
});

test('new recovery codes replace the old ones after confirming', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...sessions,
    [get]: Response.json({ ...status, authenticator: true, recoveryCodesLeft: 1 }),
    'POST /api/auth/mfa/recovery-codes': Response.json({ recoveryCodes: ['eeee-ffff'] }),
  });
  const { history } = open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Get new recovery codes' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.click(dialog.getByRole('button', { name: 'Get new recovery codes' }));

  expect(await mfa.findByRole('list', { name: 'Recovery codes' })).toHaveTextContent('eeee-ffff');

  await user.click(screen.getAllByRole('link', { name: 'Home' })[0]!);
  const leave = within(await screen.findByRole('dialog', { name: /Leave without saving/ }));
  await user.click(leave.getByRole('button', { name: 'Stay' }));
  expect(history.location.pathname).toBe('/manage/account');
  await user.click(await mfa.findByRole('button', { name: "I've saved them" }));
  expect(mfa.getByText('You have new recovery codes.')).toHaveFocus();
});

test('a demo persona sees its methods and can change nothing', async () => {
  serve({
    'GET /api/backoffice/me': Response.json({
      ...owner,
      demo: { persona: 'owner', personas: [{ key: 'owner', role: 'Owner' }] },
    }),
    ...sessions,
    [get]: Response.json({ ...status, authenticator: true, passkeys: [laptop] }),
  });
  open('/manage/account');
  const mfa = await section();

  expect(mfa.getByText('The authenticator app is on.')).toBeVisible();
  expect(mfa.getByText('Passkeys: Work laptop.')).toBeVisible();
  expect(mfa.queryByRole('button')).not.toBeInTheDocument();
  expect(
    screen.queryByRole('button', { name: 'Sign out everywhere else' }),
  ).not.toBeInTheDocument();
});

test.each(['app', 'passkey'])(
  'a member who must set MFA up does it with an %s, saves the codes and gets in',
  async (kind) => {
    const user = userEvent.setup();
    stubPasskeys(() => Promise.resolve({ toJSON: () => ({ id: 'key-1' }) }));
    const recoveryCodes = ['aaaa-bbbb'];
    const sent = serve({
      'GET /api/backoffice/me': [problem(403, 'auth.mfa_setup_required'), Response.json(owner)],
      'POST /api/auth/mfa/authenticator/setup': Response.json({
        sharedKey: 'abcd',
        authenticatorUri: 'otpauth://totp/Demo:olive',
      }),
      'POST /api/auth/mfa/authenticator/confirm': Response.json({ recoveryCodes }),
      'POST /api/auth/mfa/passkeys/options': Response.json({ challenge: 'abc' }),
      'POST /api/auth/mfa/passkeys': Response.json({ passkey: laptop, recoveryCodes }),
    });
    const { history, queryClient } = open('/manage/');

    if (kind === 'app') {
      await user.click(await screen.findByRole('button', { name: 'Set up an authenticator app' }));
      await user.type(await screen.findByLabelText('Code from the app'), '123456');
      await user.click(screen.getByRole('button', { name: 'Turn on the authenticator app' }));
    } else {
      await user.click(await screen.findByRole('button', { name: 'Add a passkey' }));
    }

    expect(await screen.findByRole('list', { name: 'Recovery codes' })).toBeVisible();
    queryClient.setQueryData(
      sessionKey,
      { state: 'mfa-setup' },
      { updatedAt: Date.now() - 60_000 },
    );
    window.dispatchEvent(new Event('visibilitychange'));
    await user.click(screen.getByRole('button', { name: "I've saved them" }));

    expect(await screen.findByRole('heading', { name: 'Harbor Grill' })).toBeVisible();
    expect(history.location.pathname).toBe('/manage/');
    expect(sent.filter(({ path }) => path === '/api/backoffice/me')).toHaveLength(2);
  },
);

test('a session that ended during MFA setup goes to sign-in', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/backoffice/me': problem(403, 'auth.mfa_setup_required'),
    'POST /api/auth/mfa/authenticator/setup': signedOutReply(),
  });
  const { history } = open('/manage/mfa-setup');

  await user.click(await screen.findByRole('button', { name: 'Set up an authenticator app' }));

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(await screen.findByLabelText('Email')).toBeVisible();
});

test('leaving with unsaved recovery codes goes on once confirmed', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...sessions,
    [get]: Response.json({ ...status, authenticator: true, recoveryCodesLeft: 1 }),
    'POST /api/auth/mfa/recovery-codes': Response.json({ recoveryCodes: ['eeee-ffff'] }),
  });
  const { history } = open('/manage/account');
  const mfa = await section();
  await user.click(mfa.getByRole('button', { name: 'Get new recovery codes' }));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', {
      name: 'Get new recovery codes',
    }),
  );
  await mfa.findByRole('list', { name: 'Recovery codes' });

  await user.click(screen.getAllByRole('link', { name: 'Home' })[0]!);
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Leave' }),
  );

  await waitFor(() => expect(history.location.pathname).toBe('/manage/'));
});

test('a passkey is asked for once while the browser waits for the person', async () => {
  const user = userEvent.setup();
  let approve: (credential: unknown) => void = () => {};
  stubPasskeys(() => new Promise((resolve) => (approve = resolve)));
  const sent = serve({
    ...me,
    ...sessions,
    [get]: Response.json(status),
    'POST /api/auth/mfa/passkeys/options': Response.json({ challenge: 'abc' }),
    'POST /api/auth/mfa/passkeys': Response.json({ passkey: laptop, recoveryCodes: [] }),
  });
  open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Add a passkey' }));
  const waiting = await mfa.findByRole('button', { name: 'Waiting for your passkey…' });
  await user.type(mfa.getByLabelText('Passkey name'), 'Laptop{Enter}');
  await user.click(waiting);
  expect(sent.filter(({ path }) => path.endsWith('/options'))).toHaveLength(1);

  approve({ toJSON: () => ({ id: 'key-1' }) });
  expect(await mfa.findByText('Passkey added.')).toBeVisible();
});

test('setup can start again with a new key', async () => {
  const user = userEvent.setup();
  const uri = 'otpauth://totp/Demo:olive';
  serve({
    ...me,
    ...sessions,
    [get]: Response.json(status),
    'POST /api/auth/mfa/authenticator/setup': [
      Response.json({ sharedKey: 'abcd', authenticatorUri: uri }),
      problem(500, 'server.error'),
      Response.json({ sharedKey: 'wxyz', authenticatorUri: uri }),
    ],
  });
  open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Set up an authenticator app' }));
  expect(await mfa.findByText('abcd')).toBeVisible();
  await user.click(mfa.getByRole('button', { name: 'Start again with a new key' }));
  expect(await mfa.findByRole('alert')).toHaveTextContent("Couldn't start the setup.");
  expect(mfa.getByText('abcd')).toBeVisible();
  await user.click(mfa.getByRole('button', { name: 'Start again with a new key' }));
  expect(await mfa.findByText('wxyz')).toBeVisible();
});

test('a refused removal reads the methods again', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...sessions,
    [get]: [Response.json({ ...status, passkeys: [laptop] }), Response.json(status)],
    'DELETE /api/auth/mfa/passkeys/key-1': problem(404, 'not_found', {
      detail: "That passkey isn't on your account.",
    }),
  });
  open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Remove passkey Work laptop' }));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Remove' }),
  );

  expect(await mfa.findByRole('alert')).toHaveTextContent("That passkey isn't on your account.");
  await waitFor(() => expect(mfa.getByRole('alert').parentElement).toHaveFocus());
  await waitFor(() =>
    expect(mfa.queryByRole('button', { name: /Remove passkey/ })).not.toBeInTheDocument(),
  );
});

test('a setup refused because an app is already on keeps its reason on screen', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json(status),
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 10 }),
    ],
    'POST /api/auth/mfa/authenticator/setup': problem(409, 'mfa.authenticator_on', {
      detail: 'Turn the authenticator app off before setting up another one.',
    }),
  });
  open('/manage/account');
  const mfa = await section();

  await user.click(mfa.getByRole('button', { name: 'Set up an authenticator app' }));

  expect(await mfa.findByRole('button', { name: 'Turn off the authenticator app' })).toBeVisible();
  expect(mfa.getByRole('alert')).toHaveTextContent('An authenticator app is already on.');
  await waitFor(() => expect(mfa.getByRole('alert').parentElement).toHaveFocus());
});

test('going back from the codes of a required setup asks first', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/backoffice/me': [signedOutReply(), problem(403, 'auth.mfa_setup_required')],
    'POST /api/auth/mfa/authenticator/setup': Response.json({
      sharedKey: 'abcd',
      authenticatorUri: 'otpauth://totp/Demo:olive',
    }),
    'POST /api/auth/mfa/authenticator/confirm': Response.json({ recoveryCodes: ['aaaa-bbbb'] }),
  });
  // Only the browser's own history asks blockers about Back.
  window.history.replaceState(null, '', '/manage/sign-in');
  const { history, queryClient } = open('/manage/sign-in', createBrowserHistory());
  await screen.findByRole('heading');
  queryClient.setQueryData(sessionKey, { state: 'mfa-setup' });
  history.push('/manage/mfa-setup');
  await user.click(await screen.findByRole('button', { name: 'Set up an authenticator app' }));
  await user.type(await screen.findByLabelText('Code from the app'), '123456');
  await user.click(screen.getByRole('button', { name: 'Turn on the authenticator app' }));
  await screen.findByRole('list', { name: 'Recovery codes' });

  history.back();

  const leave = within(await screen.findByRole('dialog', { name: /Leave without saving/ }));
  await user.click(leave.getByRole('button', { name: 'Stay' }));
  expect(await screen.findByRole('list', { name: 'Recovery codes' })).toBeVisible();
  history.destroy();
});

test('a wrong code is not held against an app that turns out to be on', async () => {
  const user = userEvent.setup();
  serve({
    ...me,
    ...sessions,
    [get]: [
      Response.json(status),
      Response.json({ ...status, authenticator: true, recoveryCodesLeft: 10 }),
    ],
    'POST /api/auth/mfa/authenticator/setup': Response.json({
      sharedKey: 'abcd',
      authenticatorUri: 'otpauth://totp/Demo:olive',
    }),
    'POST /api/auth/mfa/authenticator/confirm': problem(400, 'mfa.code_invalid', {
      detail: 'Start the setup again if it keeps failing.',
    }),
  });
  open('/manage/account');
  const mfa = await section();
  await user.click(mfa.getByRole('button', { name: 'Set up an authenticator app' }));
  await user.type(await mfa.findByLabelText('Code from the app'), '123456');
  await user.click(mfa.getByRole('button', { name: 'Turn on the authenticator app' }));

  expect(await mfa.findByRole('button', { name: 'Turn off the authenticator app' })).toBeVisible();
  expect(mfa.getByRole('alert')).toHaveTextContent('An authenticator app is already on.');
});
