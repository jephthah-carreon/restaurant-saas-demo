import { createBrowserHistory } from '@tanstack/react-router';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const setupSession = { ...fullSession, mfaSetupRequired: true };

test('setup shows the key, refuses a wrong code, then shows the recovery codes once', async () => {
  const user = userEvent.setup();
  let confirmed = false;
  serve({
    'GET /api/platform/auth/session': () => Response.json(confirmed ? fullSession : setupSession),
    'POST /api/platform/auth/mfa/authenticator/setup': Response.json({
      sharedKey: 'abcd efgh ijkl',
      authenticatorUri: 'otpauth://totp/Demo:staff?secret=ABCDEFGHIJKL',
    }),
    'POST /api/platform/auth/mfa/authenticator/confirm': [
      problem(400, 'mfa.code_invalid', { detail: "The code doesn't match." }),
      () => {
        confirmed = true;
        return Response.json({ recoveryCodes: ['aaaa-bbbb', 'cccc-dddd'] });
      },
    ],
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  // Only the browser's own history asks before the tab closes.
  window.history.replaceState(null, '', '/mfa-setup');
  const history = createBrowserHistory();
  const { router } = open('/mfa-setup', history);

  await user.click(await screen.findByRole('button', { name: 'Start setup' }, wait));
  expect(await screen.findByRole('definition')).toHaveTextContent('abcd efgh ijkl');
  expect(screen.getByText(/^Add this key/)).toHaveFocus();
  expect(screen.getByRole('link', { name: 'open it in the app' })).toHaveAttribute(
    'href',
    'otpauth://totp/Demo:staff?secret=ABCDEFGHIJKL',
  );

  await user.type(screen.getByLabelText('Code from the app'), '000000');
  await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
  expect(await screen.findByRole('alert')).toHaveTextContent("The code doesn't match.");

  await user.clear(screen.getByLabelText('Code from the app'));
  await user.type(screen.getByLabelText('Code from the app'), '123456');
  await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
  expect(await screen.findByRole('list', { name: 'Recovery codes' })).toHaveTextContent(
    'aaaa-bbbbcccc-dddd',
  );

  expect(screen.getByText(/^MFA is on/)).toHaveFocus();
  const closing = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(closing);
  expect(closing.defaultPrevented).toBe(true);
  void router.navigate({ to: '/sign-in' });
  const asks = await screen.findByRole('dialog', {
    name: 'Leave without saving your recovery codes?',
  });
  await user.click(within(asks).getByRole('button', { name: 'Stay' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByRole('list', { name: 'Recovery codes' })).toBeVisible();

  await user.click(screen.getByRole('button', { name: "I've saved them" }));
  await waitFor(() => expect(router.state.location.pathname).toBe('/'), wait);
  history.destroy();
});

test.each(['start', 'confirm'])(
  'a session ended before the %s step goes to sign-in',
  async (step) => {
    const user = userEvent.setup();
    const ended = new Response(null, { status: 401 });
    serve({
      'GET /api/platform/auth/session': Response.json(setupSession),
      'POST /api/platform/auth/mfa/authenticator/setup':
        step === 'start'
          ? ended
          : Response.json({ sharedKey: 'abcd', authenticatorUri: 'otpauth://totp/Demo:staff' }),
      'POST /api/platform/auth/mfa/authenticator/confirm': ended,
    });
    const { router } = open('/mfa-setup');

    await user.click(await screen.findByRole('button', { name: 'Start setup' }, wait));
    if (step === 'confirm') {
      await user.type(await screen.findByLabelText('Code from the app'), '123456');
      await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
    }

    await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
  },
);

test('without a session the page sends you to sign in', async () => {
  serve({ 'GET /api/platform/auth/session': new Response(null, { status: 401 }) });
  const { router } = open('/mfa-setup');

  await waitFor(() => expect(router.state.location.pathname).toBe('/sign-in'), wait);
});

test('a session that already has MFA skips setup', async () => {
  serve({
    'GET /api/platform/auth/session': Response.json(fullSession),
    'GET /api/platform/tenants': Response.json({ tenants: [] }),
  });
  const { router } = open('/mfa-setup');

  await waitFor(() => expect(router.state.location.pathname).toBe('/'), wait);
});

test('start setup is disabled while it runs, so a double click asks for one key', async () => {
  const user = userEvent.setup();
  let release = () => {};
  const sent = serve({
    'GET /api/platform/auth/session': Response.json(setupSession),
    'POST /api/platform/auth/mfa/authenticator/setup': () =>
      new Promise<Response>((resolve) => {
        release = () =>
          resolve(Response.json({ sharedKey: 'abcd', authenticatorUri: 'otpauth://totp/x' }));
      }),
  });
  open('/mfa-setup');

  const start = await screen.findByRole('button', { name: 'Start setup' }, wait);
  await user.dblClick(start);
  expect(screen.getByRole('button', { name: 'Starting…' })).toHaveAttribute(
    'aria-disabled',
    'true',
  );
  release();

  expect(await screen.findByRole('definition')).toHaveTextContent('abcd');
  expect(sent.filter((request) => request.method === 'POST')).toHaveLength(1);
});

test('a lost connection while starting says so', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/platform/auth/session': Response.json(setupSession),
    'POST /api/platform/auth/mfa/authenticator/setup': () => {
      throw new TypeError('Failed to fetch');
    },
  });
  open('/mfa-setup');

  await user.click(await screen.findByRole('button', { name: 'Start setup' }, wait));

  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't reach the server.");
});

test('after setup the admin goes on to the page they were going to', async () => {
  const user = userEvent.setup();
  let confirmed = false;
  serve({
    'GET /api/platform/auth/session': () => Response.json(confirmed ? fullSession : setupSession),
    'POST /api/platform/auth/mfa/authenticator/setup': Response.json({
      sharedKey: 'abcd efgh ijkl',
      authenticatorUri: 'otpauth://totp/Demo:staff?secret=ABCDEFGHIJKL',
    }),
    'POST /api/platform/auth/mfa/authenticator/confirm': () => {
      confirmed = true;
      return Response.json({ recoveryCodes: ['aaaa-bbbb'] });
    },
    'GET /api/platform/support-sessions': Response.json({ sessions: [] }),
  });
  const { router } = open('/support?session=s1&ask=end');

  await user.click(await screen.findByRole('button', { name: 'Start setup' }, wait));
  await user.type(await screen.findByLabelText('Code from the app'), '123456');
  await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
  await user.click(await screen.findByRole('button', { name: "I've saved them" }, wait));

  await waitFor(() => expect(router.state.location.pathname).toBe('/support'), wait);
  expect(router.state.location.search).toMatchObject({ session: 's1' });
});
