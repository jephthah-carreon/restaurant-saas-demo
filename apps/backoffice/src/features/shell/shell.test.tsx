import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { SessionEndedError } from '../../shared/api';
import { sessionKey } from '../../shared/session';
import { austin, chicago, open, owner, problem, serve, signedOutReply } from '../../test/serve';

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const me = 'GET /api/backoffice/me';
const home = () => screen.findByRole('heading', { level: 1, name: 'Harbor Grill' });

test('the layout names the restaurant, the person and their role, with no demo banner', async () => {
  serve({ [me]: Response.json(owner) });
  open('/manage/');

  await home();
  const menu = screen.getByRole('navigation', { name: 'Back office' });
  expect(menu).toHaveTextContent('Olive Owner');
  expect(within(menu).getByRole('link', { name: 'Home' })).toHaveAttribute('aria-current', 'page');
  expect(screen.queryByText(/You are signed in as/)).not.toBeInTheDocument();
});

test('the chosen store is kept for the next visit', async () => {
  const user = userEvent.setup();
  serve({ [me]: Response.json(owner) });
  const first = open('/manage/');
  await home();
  const switcher = screen.getByRole('combobox', { name: 'Store' });
  expect(
    within(switcher)
      .getAllByRole('option')
      .map((option) => option.textContent),
  ).toEqual(['All stores', 'Austin', 'Chicago']);

  await user.selectOptions(switcher, 'Chicago');
  expect(screen.getByText(/looking at Chicago/)).toBeVisible();
  first.queryClient.clear();
  document.body.replaceChildren();
  open('/manage/');

  expect(await screen.findByText(/looking at Chicago/)).toBeVisible();
});

test('a kept store the person no longer works in is ignored', async () => {
  localStorage.setItem('backoffice.store', '0b0f7c1e-0000-4000-8000-0000000000ff');
  serve({
    [me]: Response.json({
      ...owner,
      stores: { allStores: false, storeIds: [austin.id, chicago.id], open: [austin, chicago] },
    }),
  });
  open('/manage/');

  expect(await screen.findByText(/looking at all your stores/)).toBeVisible();
});

test('someone with one store sees its name and no switcher', async () => {
  serve({
    [me]: Response.json({
      ...owner,
      stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
    }),
  });
  open('/manage/');

  expect(await screen.findByText(/looking at Chicago/)).toBeVisible();
  expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
});

test('a demo visitor sees their persona and links to the other ones', async () => {
  serve({
    [me]: Response.json({
      ...owner,
      role: { ...owner.role, name: 'Manager' },
      demo: {
        persona: 'manager',
        personas: [
          { key: 'manager', role: 'Manager' },
          { key: 'owner', role: 'Owner' },
        ],
      },
    }),
  });
  open('/manage/');

  expect(await screen.findByText('You are signed in as Manager at Harbor Grill.')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Switch to Owner' })).toHaveAttribute(
    'href',
    '/demo/start?persona=owner&next=%2Fmanage%2F',
  );
  expect(screen.queryByRole('link', { name: 'Switch to Manager' })).not.toBeInTheDocument();
});

test('an unknown address keeps the menu, with breadcrumbs back home', async () => {
  const user = userEvent.setup();
  serve({ [me]: Response.json(owner) });
  const { history } = open('/manage/orders/42');

  expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeVisible();
  const trail = screen.getByRole('navigation', { name: 'Breadcrumb' });
  expect(trail).toHaveTextContent('Home/Not found');
  await user.click(within(trail).getByRole('link', { name: 'Home' }));

  await home();
  expect(history.location.pathname).toBe('/manage/');
});

test('signing out goes to sign-in; a failed one says so and stays', async () => {
  const user = userEvent.setup();
  serve({
    [me]: Response.json(owner),
    'POST /api/auth/sign-out': [problem(500, 'server.error'), new Response(null, { status: 204 })],
  });
  const { history, queryClient } = open('/manage/');
  await home();
  expect(document.title).toBe('Home · Back office');
  queryClient.setQueryData(['orders'], 'the orders Olive saw');

  await user.click(screen.getByRole('button', { name: 'Sign out' }));
  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't sign out. Try again.");
  await user.click(screen.getByRole('button', { name: 'Sign out' }));
  await waitFor(() => expect(queryClient.getQueryData(['orders'])).toBeUndefined());

  await waitFor(() => expect(history.location.href).toBe('/manage/sign-in?next=%2F'));
});

test('a read answered 401 mid-visit sends the person to sign-in', async () => {
  serve({ [me]: [Response.json(owner), signedOutReply()] });
  const { history, queryClient } = open('/manage/');
  await home();

  await act(() =>
    queryClient
      .fetchQuery({ queryKey: ['orders'], queryFn: () => Promise.reject(new SessionEndedError()) })
      .catch(() => undefined),
  );

  await waitFor(() => expect(history.location.pathname).toBe('/manage/sign-in'));
  expect(await screen.findByLabelText('Email')).toBeVisible();
  expect(queryClient.getQueryData(sessionKey)).toEqual({ state: 'signed-out' });
});

test('whoever signs in next sees nothing the last person had loaded', async () => {
  const user = userEvent.setup();
  serve({
    [me]: [Response.json(owner), Response.json({ ...owner, displayName: 'Max Manager' })],
    'POST /api/auth/sign-in': Response.json({ mfaSetupRequired: false }),
  });
  const { queryClient } = open('/manage/');
  await home();
  queryClient.setQueryData(['orders'], 'the orders Olive saw');
  await act(() =>
    queryClient
      .fetchQuery({
        queryKey: ['orders'],
        staleTime: 0,
        queryFn: () => Promise.reject(new SessionEndedError()),
      })
      .catch(() => undefined),
  );

  await user.type(await screen.findByLabelText('Email'), 'max@demo.test');
  await user.type(screen.getByLabelText('Password'), 'correct horse');
  await user.click(screen.getByRole('button', { name: 'Sign in' }));

  expect(await screen.findByText('Max Manager')).toBeVisible();
  expect(queryClient.getQueryData(['orders'])).toBeUndefined();
});

test('when the session check itself fails the page can be tried again', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  const user = userEvent.setup();
  const fault = problem(500, 'server.error');
  serve({ [me]: [fault, fault, Response.json(owner)] });
  open('/manage/');

  await user.click(await screen.findByRole('button', { name: 'Try again' }));

  await home();
  vi.restoreAllMocks();
});
