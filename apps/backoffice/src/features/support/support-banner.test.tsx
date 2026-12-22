import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { browser } from '../../shared/browser';
import { open, owner, serve } from '../../test/serve';

const wait = { timeout: 10_000 };
const adminUrl =
  'https://admin.demo.localhost/support?session=0b0f7c1e-0000-4000-8000-0000000000aa';

function supportMe(support: { readOnly?: boolean; minutesLeft?: number } = {}) {
  return {
    ...owner,
    displayName: 'Support: Avery Staff (platform staff)',
    role: { id: '00000000-0000-0000-0000-000000000000', name: 'Platform Support' },
    support: {
      sessionId: '0b0f7c1e-0000-4000-8000-0000000000aa',
      adminName: 'Avery Staff',
      endsAt: new Date(Date.now() + (support.minutesLeft ?? 30) * 60_000 - 1_000).toISOString(),
      readOnly: support.readOnly ?? true,
      adminUrl,
    },
  };
}

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test('a read-only support session shows an amber banner with the time left and a way to allow changes', async () => {
  serve({ 'GET /api/backoffice/me': Response.json(supportMe()) });
  open('/manage/');

  const sentence = await screen.findByText(
    'Support session: Avery Staff can look but not change anything.',
    {},
    wait,
  );
  expect(sentence.closest('[role=status]')).not.toBeNull();
  const countdown = screen.getByText('30 minutes left; it also ends after 15 minutes without use.');
  expect(countdown.closest('[role=status],[role=alert]')).toBeNull();
  const allow = screen.getByRole('link', { name: 'Allow changes' });
  expect(allow).toHaveAttribute('href', `${adminUrl}&ask=allow`);
  expect(allow).toHaveAttribute('target', '_blank');
  expect(allow).toHaveAttribute('rel', 'noopener noreferrer');
  expect(screen.getByRole('button', { name: 'End session' })).toBeVisible();
});

test('once changes are allowed the banner turns red and stops offering to allow them', async () => {
  serve({ 'GET /api/backoffice/me': Response.json(supportMe({ readOnly: false })) });
  open('/manage/');

  const alert = await screen.findByRole('alert', {}, wait);
  expect(alert).toHaveTextContent(/^Support session: Avery Staff can make changes\.$/);
  expect(screen.queryByRole('link', { name: 'Allow changes' })).toBeNull();
  expect(screen.getByRole('button', { name: 'End session' })).toBeVisible();
});

test('the banner counts down and says when the 60-minute limit is reached', async () => {
  vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'], shouldAdvanceTime: true });
  serve({ 'GET /api/backoffice/me': Response.json(supportMe({ minutesLeft: 1 })) });
  open('/manage/');

  expect(await screen.findByText(/1 minute left/, {}, wait)).toBeVisible();
  await act(async () => {
    vi.advanceTimersByTime(75_000);
    await Promise.resolve();
  });

  expect(await screen.findByText(/reached its 60-minute limit/)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Allow changes' })).toBeNull();
  expect(screen.getByRole('button', { name: 'End session' })).toBeVisible();
});

test('ending the session signs out here and takes the tab to the admin app to confirm', async () => {
  const user = userEvent.setup();
  const leave = vi.spyOn(browser, 'leave').mockImplementation(() => undefined);
  const sent = serve({
    'GET /api/backoffice/me': Response.json(supportMe()),
    'POST /api/auth/sign-out': new Response(null, { status: 204 }),
  });
  open('/manage/');

  await user.click(await screen.findByRole('button', { name: 'End session' }, wait));

  await waitFor(() => expect(leave).toHaveBeenCalledWith(`${adminUrl}&ask=end`));
  expect(sent.some(({ method, path }) => method === 'POST' && path === '/api/auth/sign-out')).toBe(
    true,
  );
});

test('a failed sign-out keeps the tab here and says so', async () => {
  const user = userEvent.setup();
  const leave = vi.spyOn(browser, 'leave').mockImplementation(() => undefined);
  serve({
    'GET /api/backoffice/me': Response.json(supportMe()),
    'POST /api/auth/sign-out': new Response(null, { status: 500 }),
  });
  open('/manage/');

  await user.click(await screen.findByRole('button', { name: 'End session' }, wait));

  expect(await screen.findByRole('alert')).toHaveTextContent(
    "Couldn't end the session here. Try again.",
  );
  expect(leave).not.toHaveBeenCalled();
  expect(screen.getByRole('button', { name: 'End session' })).toBeEnabled();
  expect(screen.getByRole('button', { name: 'End session' })).toHaveFocus();
});

test('the restaurant’s own staff see no support banner', async () => {
  serve({ 'GET /api/backoffice/me': Response.json(owner) });
  open('/manage/');

  expect(await screen.findByText('Olive Owner', {}, wait)).toBeVisible();
  expect(screen.queryByText(/Support session/)).toBeNull();
});

test('a support visit has no account page in the menu, since it has no staff account', async () => {
  serve({ 'GET /api/backoffice/me': Response.json(supportMe()) });
  open('/manage/');

  const menu = await screen.findByRole('navigation', { name: 'Back office' }, wait);

  expect(within(menu).getByRole('link', { name: 'Home' })).toBeVisible();
  expect(within(menu).queryByRole('link', { name: 'Your account' })).toBeNull();
});
