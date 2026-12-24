import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { fullSession, open, plans, problem, serve, standardPlan } from '../../test/serve';

const wait = { timeout: 10_000 };
const sessions = '/api/platform/support-sessions';
const tenant = {
  id: 't1',
  slug: 'olive',
  name: 'Olive Kitchen',
  market: 'us',
  currency: 'USD',
  timeZone: 'America/New_York',
  status: 'active',
  isSeeded: false,
  isVisitors: false,
  storeCount: 1,
  hosts: [{ host: 'olive.demo.localhost', isPrimary: true }],
  etag: '"AAAAAAAAB9E="',
};
const mine = {
  id: 'x1',
  tenantId: 't1',
  tenantName: 'Olive Kitchen',
  isTenantSeeded: false,
  adminName: 'Avery Staff',
  isYours: true,
  reason: 'Ticket 1042',
  startedAt: '2026-12-18T17:00:00Z',
  expiresAt: '2026-12-18T18:00:00Z',
  changesAllowed: false,
};
const blakes = { ...mine, id: 'x2', adminName: 'Blake Ops', isYours: false };
const session = { 'GET /api/platform/auth/session': Response.json(fullSession) };
const page = {
  ...session,
  'GET /api/platform/tenants/t1': Response.json(tenant),
  'GET /api/platform/plans': Response.json({ plans }),
  'GET /api/platform/tenants/t1/plan': Response.json(standardPlan),
  'GET /api/platform/tenants/t1/stores': Response.json({ stores: [] }),
  'GET /api/platform/tenants/t1/members': Response.json({ members: [] }),
};
const open1 = (...rows: unknown[]) => Response.json({ sessions: rows });

test('the page lists who is in which restaurant and why, and ends a session', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${sessions}`]: [open1(mine, blakes), open1(mine)],
    [`POST ${sessions}/x2/end`]: new Response(null, { status: 204 }),
  });
  open('/support');

  expect(await screen.findByText('Avery Staff (you) in Olive Kitchen', {}, wait)).toBeVisible();
  expect(screen.getAllByText('Ticket 1042')).toHaveLength(2);
  await user.click(screen.getByRole('button', { name: 'End session: Blake Ops in Olive Kitchen' }));

  const done = await screen.findByText(/Ended the support session of Blake Ops/);
  expect(done).toHaveFocus();
  expect(screen.queryByText('Blake Ops in Olive Kitchen')).not.toBeInTheDocument();
  expect(sent.filter(({ method }) => method === 'POST')).toHaveLength(1);
});

test('with none open the page says so', async () => {
  serve(session);
  open('/support');

  expect(await screen.findByText('No support sessions are open.', {}, wait)).toBeVisible();
});

test('a failed load says so', async () => {
  serve({ ...session, [`GET ${sessions}`]: problem(500, 'server.error') });
  open('/support');

  expect(await screen.findByRole('alert', {}, wait)).toHaveTextContent('didn’t load');
});

test('starting from the tenant page needs a reason, then shows the session', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...page,
    [`GET ${sessions}`]: [open1(), open1(mine)],
    [`POST ${sessions}`]: Response.json(mine, { status: 201 }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Start support session' }, wait));
  const dialog = within(screen.getByRole('dialog'));
  await user.click(dialog.getByRole('button', { name: 'Start session' }));
  expect(await dialog.findByText('Enter a reason.')).toBeVisible();
  await user.type(dialog.getByLabelText('Reason'), ' Ticket 1042 ');
  await user.click(dialog.getByRole('button', { name: 'Start session' }));

  expect(await screen.findByText('Support session started in Olive Kitchen.')).toBeVisible();
  expect(await screen.findByText('Avery Staff (you) in Olive Kitchen')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Start support session' })).not.toBeInTheDocument();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({
    tenantId: 't1',
    reason: 'Ticket 1042',
  });
});

test('a refused start shows why and keeps the reason for the next try', async () => {
  const user = userEvent.setup();
  serve({
    ...page,
    [`POST ${sessions}`]: problem(409, 'support.session_active', {
      detail: 'You already have a support session open.',
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Start support session' }, wait));
  await user.type(screen.getByLabelText('Reason'), 'Ticket 1042');
  await user.click(screen.getByRole('button', { name: 'Start session' }));

  expect(await screen.findByText('You already have a support session open.')).toBeVisible();
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await user.click(screen.getByRole('button', { name: 'Start support session' }));
  expect(screen.getByLabelText('Reason')).toHaveValue('Ticket 1042');
});

test('your open session here opens the back office in a new tab', async () => {
  const user = userEvent.setup();
  const tab = { opener: window as Window | null, location: { href: '' }, close: vi.fn() };
  const opened = vi.spyOn(window, 'open').mockReturnValue(tab as unknown as Window);
  const url = 'https://olive.demo.localhost/manage/support#code=abc';
  const sent = serve({
    ...page,
    [`GET ${sessions}`]: open1(mine),
    [`POST ${sessions}/x1/handoff`]: Response.json({ url }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Open back office' }, wait));

  expect(await screen.findByText('Opening the back office of Olive Kitchen.')).toBeVisible();
  expect(opened).toHaveBeenCalledWith('', '_blank');
  expect(tab.location.href).toBe(url);
  expect(tab.opener).toBeNull();
  expect(
    sent.some(({ method, path }) => method === 'POST' && path === `${sessions}/x1/handoff`),
  ).toBe(true);
  opened.mockRestore();
});

test('a blocked tab leaves a link to open instead', async () => {
  const user = userEvent.setup();
  const opened = vi.spyOn(window, 'open').mockReturnValue(null);
  const url = 'https://olive.demo.localhost/manage/support#code=abc';
  serve({
    ...page,
    [`GET ${sessions}`]: open1(mine),
    [`POST ${sessions}/x1/handoff`]: Response.json({ url }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Open back office' }, wait));

  expect(await screen.findByRole('link', { name: 'Open the back office' })).toHaveAttribute(
    'href',
    url,
  );
  opened.mockRestore();
});

test('a refused handoff closes the tab and says why', async () => {
  const user = userEvent.setup();
  const tab = { opener: null, location: { href: '' }, close: vi.fn() };
  const opened = vi.spyOn(window, 'open').mockReturnValue(tab as unknown as Window);
  serve({
    ...page,
    [`GET ${sessions}`]: open1(mine),
    [`POST ${sessions}/x1/handoff`]: problem(404, 'not_found', {
      detail: 'You have no open support session with that id.',
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Open back office' }, wait));

  expect(await screen.findByText('You have no open support session with that id.')).toBeVisible();
  expect(tab.close).toHaveBeenCalled();
  expect(tab.location.href).toBe('');
  opened.mockRestore();
});

test('an open session elsewhere has to end first', async () => {
  serve({
    ...page,
    [`GET ${sessions}`]: open1({ ...mine, tenantId: 't2', tenantName: 'Fig & Co' }),
  });
  open('/tenants/t1');

  expect(await screen.findByText(/You have a session open in Fig & Co/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Start support session' })).not.toBeInTheDocument();
});

test.each([
  ['a suspended tenant', { ...tenant, status: 'suspended' }, fullSession],
  ['a demo admin on an ordinary tenant', tenant, { ...fullSession, isDemo: true }],
])('%s has no support access', async (_, shown, signedIn) => {
  serve({
    ...page,
    'GET /api/platform/auth/session': Response.json(signedIn),
    'GET /api/platform/tenants/t1': Response.json(shown),
  });
  open('/tenants/t1');

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Olive Kitchen' }, wait),
  ).toBeVisible();
  expect(screen.queryByRole('heading', { name: 'Support access' })).not.toBeInTheDocument();
});

test('the back office banner’s Allow changes opens the dialog for your session and allows them with a reason', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${sessions}`]: [open1(mine, blakes), open1({ ...mine, changesAllowed: true }, blakes)],
    [`POST ${sessions}/x1/allow-changes`]: new Response(null, { status: 204 }),
  });
  const { router } = open('/support?session=x1&ask=allow');

  const dialog = await screen.findByRole(
    'dialog',
    { name: 'Allow changes in Olive Kitchen?' },
    wait,
  );
  await user.click(within(dialog).getByRole('button', { name: 'Allow changes' }));
  expect(await within(dialog).findByText('Enter a reason.')).toBeVisible();
  await user.type(within(dialog).getByLabelText('Reason for changes'), 'Rename a device');
  await user.click(within(dialog).getByRole('button', { name: 'Allow changes' }));

  expect(await screen.findByText(/Changes allowed in Olive Kitchen/)).toHaveFocus();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({ reason: 'Rename a device' });
  await waitFor(() => expect(router.state.location.search).toEqual({}));
  expect(await screen.findByText(/Changes allowed\.$/)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^Allow changes/ })).toBeNull();
});

test('the banner’s End session asks first and ends only on confirmation', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...session,
    [`GET ${sessions}`]: [open1(mine), open1()],
    [`POST ${sessions}/x1/end`]: new Response(null, { status: 204 }),
  });
  open('/support?session=x1&ask=end');

  const dialog = await screen.findByRole(
    'dialog',
    { name: 'End your support session in Olive Kitchen?' },
    wait,
  );
  expect(sent.filter(({ method }) => method === 'POST')).toHaveLength(0);
  await user.click(within(dialog).getByRole('button', { name: 'End session' }));

  expect(await screen.findByText(/Ended the support session of Avery Staff/)).toBeVisible();
  expect(sent.filter(({ method }) => method === 'POST').map(({ path }) => path)).toEqual([
    `${sessions}/x1/end`,
  ]);
});

test('cancelling the banner’s End session ends nothing', async () => {
  const user = userEvent.setup();
  const sent = serve({ ...session, [`GET ${sessions}`]: open1(mine) });
  const { router } = open('/support?session=x1&ask=end');

  const dialog = await screen.findByRole('dialog', {}, wait);
  await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(router.state.location.search).toEqual({});
  expect(sent.filter(({ method }) => method === 'POST')).toHaveLength(0);
});

test('a banner link for a session that is gone, someone else’s, or already allowed opens no dialog', async () => {
  serve({ ...session, [`GET ${sessions}`]: open1({ ...mine, changesAllowed: true }, blakes) });
  open('/support?session=x2&ask=end');

  expect(await screen.findByText(/isn.t open any more, or isn.t yours/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('a banner Allow changes link for a session already allowed says so', async () => {
  serve({ ...session, [`GET ${sessions}`]: open1({ ...mine, changesAllowed: true }) });
  open('/support?session=x1&ask=allow');

  expect(
    await screen.findByText('Changes are already allowed in Olive Kitchen.', {}, wait),
  ).toBeVisible();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('your read-only session on the tenant page offers Allow changes; others’ sessions don’t', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...page,
    [`GET ${sessions}`]: open1(mine, blakes),
    [`POST ${sessions}/x1/allow-changes`]: [
      problem(403, 'auth.step_up_required'),
      new Response(null, { status: 204 }),
    ],
    'POST /api/platform/auth/step-up': new Response(null, { status: 204 }),
  });
  open('/tenants/t1');

  const allow = await screen.findByRole('button', { name: 'Allow changes: Olive Kitchen' }, wait);
  expect(screen.getAllByRole('button', { name: /^Allow changes:/ })).toHaveLength(1);
  await user.click(allow);
  const dialog = screen.getByRole('dialog', { name: 'Allow changes in Olive Kitchen?' });
  await user.type(within(dialog).getByLabelText('Reason for changes'), 'Fix');
  await user.click(within(dialog).getByRole('button', { name: 'Allow changes' }));

  const stepUp = await screen.findByRole('dialog', { name: "Confirm it's you" }, wait);
  await user.type(within(stepUp).getByLabelText('Code'), '123456');
  await user.click(within(stepUp).getByRole('button', { name: 'Confirm' }));

  expect(await screen.findByText(/Changes allowed in Olive Kitchen/, {}, wait)).toBeVisible();
  expect(
    sent.filter(({ path }) => path === `${sessions}/x1/allow-changes`).map(({ body }) => body),
  ).toEqual([{ reason: 'Fix' }, { reason: 'Fix' }]);
});

test('cancelling Allow changes clears the reason, and a banner-opened dialog returns focus to the page', async () => {
  const user = userEvent.setup();
  serve({ ...session, [`GET ${sessions}`]: open1(mine) });
  open('/support?session=x1&ask=allow');

  let dialog = await screen.findByRole('dialog', {}, wait);
  await user.type(within(dialog).getByLabelText('Reason for changes'), 'Old reason');
  await user.click(within(dialog).getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.getByRole('heading', { level: 1, name: 'Support sessions' })).toHaveFocus();

  await user.click(screen.getByRole('button', { name: 'Allow changes: Olive Kitchen' }));
  dialog = screen.getByRole('dialog');
  expect(within(dialog).getByLabelText('Reason for changes')).toHaveValue('');
});

test('cancelling Allow changes opened from the list returns focus to its button', async () => {
  const user = userEvent.setup();
  serve({ ...session, [`GET ${sessions}`]: open1(mine) });
  open('/support');

  const allow = await screen.findByRole('button', { name: 'Allow changes: Olive Kitchen' }, wait);
  await user.click(allow);
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));

  await waitFor(() => expect(allow).toHaveFocus());
});

test('a shared demo restaurant takes a short reason and shows why the server refused one', async () => {
  const user = userEvent.setup();
  serve({
    ...page,
    'GET /api/platform/tenants/t1': Response.json({ ...tenant, isSeeded: true }),
    [`POST ${sessions}`]: problem(400, 'request.invalid', {
      errors: { Reason: ['Other visitors can read this, so leave out links.'] },
    }),
  });
  open('/tenants/t1');

  await user.click(await screen.findByRole('button', { name: 'Start support session' }, wait));
  const dialog = within(screen.getByRole('dialog'));
  expect(dialog.getByText(/Other visitors can read it/)).toBeVisible();
  await user.type(dialog.getByLabelText('Reason'), 'x'.repeat(41));
  await user.click(dialog.getByRole('button', { name: 'Start session' }));
  expect(await dialog.findByText('Keep the reason to 40 characters.')).toBeVisible();
  await user.clear(dialog.getByLabelText('Reason'));
  await user.type(dialog.getByLabelText('Reason'), 'See spam.example');
  await user.click(dialog.getByRole('button', { name: 'Start session' }));

  expect(
    await screen.findByText('Other visitors can read this, so leave out links.'),
  ).toBeVisible();
});

test('allowing changes in a shared demo restaurant takes a short reason', async () => {
  const user = userEvent.setup();
  serve({ ...session, [`GET ${sessions}`]: open1({ ...mine, isTenantSeeded: true }) });
  open('/support?session=x1&ask=allow');

  const dialog = within(await screen.findByRole('dialog', {}, wait));
  await user.type(dialog.getByLabelText('Reason for changes'), 'x'.repeat(41));
  await user.click(dialog.getByRole('button', { name: 'Allow changes' }));

  expect(await dialog.findByText('Keep the reason to 40 characters.')).toBeVisible();
});
