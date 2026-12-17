import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 3000 };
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
  const { router } = open('/mfa-setup');

  await user.click(await screen.findByRole('button', { name: 'Start setup' }, wait));
  expect(await screen.findByLabelText('Setup key')).toHaveTextContent('abcd efgh ijkl');
  expect(screen.getByRole('link', { name: 'open it in the app' })).toHaveAttribute(
    'href',
    'otpauth://totp/Demo:staff?secret=ABCDEFGHIJKL',
  );

  await user.type(screen.getByLabelText('Code from the app'), '000000');
  await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
  expect(await screen.findByText("The code doesn't match.")).toBeVisible();

  await user.clear(screen.getByLabelText('Code from the app'));
  await user.type(screen.getByLabelText('Code from the app'), '123456');
  await user.click(screen.getByRole('button', { name: 'Turn on MFA' }));
  expect(await screen.findByRole('list', { name: 'Recovery codes' })).toHaveTextContent(
    'aaaa-bbbbcccc-dddd',
  );

  await user.click(screen.getByRole('button', { name: 'Continue' }));
  await waitFor(() => expect(router.state.location.pathname).toBe('/'), wait);
});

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
