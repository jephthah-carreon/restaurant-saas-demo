import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';

const wait = { timeout: 10_000 };
const mine = 'GET /api/platform/visitor-restaurant';
const make = 'POST /api/platform/visitor-restaurant';
const link = 'POST /api/platform/visitor-restaurant/link';
const bistro = {
  tenantId: 'v1',
  name: 'Corner Bistro',
  host: 'demo-07.demo.localhost',
  status: 'active',
  isReady: true,
  endsAt: '2026-12-25T04:00:00Z',
};
const none = { canCreate: true, freePlaces: 12, restaurant: null };
const made = { canCreate: false, freePlaces: 11, restaurant: bistro };
const demo = {
  'GET /api/platform/auth/session': Response.json({ ...fullSession, isDemo: true }),
  'GET /api/platform/tenants': Response.json({ tenants: [] }),
};

let tab: { opener: unknown; location: { href: string }; close: ReturnType<typeof vi.fn> } | null;

beforeEach(() => {
  tab = { opener: window, location: { href: '' }, close: vi.fn() };
  vi.spyOn(window, 'open').mockImplementation(() => tab as unknown as Window);
});

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

const section = () => screen.findByRole('region', { name: 'A restaurant of your own' }, wait);

test('a demo admin makes a restaurant and then gets the ways into it', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...demo,
    [mine]: [Response.json(none), Response.json(made)],
    [make]: Response.json(bistro, { status: 201 }),
  });
  open('/');
  const own = within(await section());

  expect(await own.findByText('12 of the demo’s 20 places are free.')).toBeVisible();
  await user.type(own.getByLabelText('Name'), ' Corner Bistro ');
  await user.selectOptions(own.getByLabelText('Market'), 'au');
  await user.click(own.getByRole('button', { name: 'Make it' }));

  expect(await own.findByRole('button', { name: 'Open the storefront' })).toBeVisible();
  expect(own.getByText('Corner Bistro')).toBeVisible();
  expect(own.getByRole('status')).toHaveTextContent('Corner Bistro is ready.');
  expect(own.getByRole('heading')).toHaveFocus();
  expect(sent.find((call) => call.method === 'POST')?.body).toEqual({
    name: 'Corner Bistro',
    market: 'au',
  });
  expect(sent.filter((call) => call.path === '/api/platform/tenants')).toHaveLength(2);
});

test('a name is checked before and by the API', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...demo,
    [mine]: Response.json(none),
    [make]: problem(400, 'request.invalid', {
      errors: { Name: ['This is a public demo, so leave out links.'] },
    }),
  });
  open('/');
  const own = within(await section());
  const name = await own.findByLabelText('Name');

  await user.click(own.getByRole('button', { name: 'Make it' }));
  expect(await own.findByText('Enter a name.')).toBeVisible();
  await user.type(name, 'x'.repeat(41));
  expect(await own.findByText('Use up to 40 characters.')).toBeVisible();
  expect(sent.some((call) => call.method === 'POST')).toBe(false);

  await user.clear(name);
  await user.type(name, 'www.example.com');
  await user.click(own.getByRole('button', { name: 'Make it' }));

  expect(await own.findByText('This is a public demo, so leave out links.')).toBeVisible();
  expect(name).toHaveFocus();
  expect(name).toHaveValue('www.example.com');
});

test('when the last place goes to someone else, it says so and the form leaves', async () => {
  const user = userEvent.setup();
  serve({
    ...demo,
    [mine]: [
      Response.json({ ...none, freePlaces: 1 }),
      Response.json({ canCreate: false, freePlaces: 0, restaurant: null }),
    ],
    [make]: problem(409, 'demo.restaurants_full', { detail: 'Every place is taken.' }),
  });
  open('/');
  const own = within(await section());

  expect(await own.findByText('1 of the demo’s 20 places is free.')).toBeVisible();
  await user.type(own.getByLabelText('Name'), 'Late');
  await user.click(own.getByRole('button', { name: 'Make it' }));

  expect(await own.findByText(/^Every place is taken right now/)).toBeVisible();
  expect(own.queryByText('Every place is taken.')).toBeNull();
  expect(own.queryByRole('button')).toBeNull();
  await waitFor(() => expect(own.getByRole('heading')).toHaveFocus());
});

test('a restaurant left half made can be finished', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...demo,
    [mine]: [
      Response.json({ ...none, restaurant: { ...bistro, isReady: false } }),
      Response.json(made),
    ],
    [make]: Response.json(bistro, { status: 201 }),
  });
  open('/');
  const own = within(await section());

  await user.click(await own.findByRole('button', { name: 'Finish the set-up' }));

  expect(await own.findByRole('button', { name: 'Open the back office' })).toBeVisible();
  expect(sent.filter((call) => call.method === 'POST')).toHaveLength(1);
});

test('a lost answer shows how far it got', async () => {
  const user = userEvent.setup();
  serve({
    ...demo,
    [mine]: [
      Response.json(none),
      Response.json({ ...none, restaurant: { ...bistro, isReady: false } }),
      Response.json(made),
    ],
    [make]: [problem(500, 'server.error'), Response.json(bistro, { status: 201 })],
  });
  open('/');
  const own = within(await section());

  await user.type(await own.findByLabelText('Name'), 'Corner Bistro');
  await user.click(own.getByRole('button', { name: 'Make it' }));
  await user.click(await own.findByRole('button', { name: 'Finish the set-up' }));

  expect(await own.findByRole('button', { name: 'Open the storefront' })).toBeVisible();
});

test('both ways in open in a tab of their own', async () => {
  const user = userEvent.setup();
  const url = 'https://demo-07.demo.localhost/visit#code=abc';
  serve({ ...demo, [mine]: Response.json(made), [link]: Response.json({ url }) });
  open('/');
  const own = within(await section());

  await user.click(await own.findByRole('button', { name: 'Open the storefront' }));
  await waitFor(() => expect(tab?.location.href).toBe(url));
  expect(tab?.opener).toBeNull();
  await user.click(own.getByRole('button', { name: 'Open the back office' }));
  await waitFor(() => expect(tab?.location.href).toBe(`${url}&to=manage`));
});

test('a blocked tab leaves a link, and a refusal its reason', async () => {
  const user = userEvent.setup();
  const url = 'https://demo-07.demo.localhost/visit#code=abc';
  serve({
    ...demo,
    [mine]: Response.json(made),
    [link]: [Response.json({ url }), problem(409, 'request.conflict', { detail: 'It is over.' })],
  });
  open('/');
  const own = within(await section());

  tab = null;
  await user.click(await own.findByRole('button', { name: 'Open the back office' }));
  expect(await own.findByRole('link', { name: 'Open the back office' })).toHaveAttribute(
    'href',
    `${url}&to=manage`,
  );

  await user.click(own.getByRole('button', { name: 'Open the storefront' }));
  expect(await own.findByText('It is over.')).toBeVisible();
  expect(own.queryByRole('link')).toBeNull();
});

test('after deleting it, another can follow in a minute', async () => {
  serve({ ...demo, [mine]: Response.json({ canCreate: false, freePlaces: 11, restaurant: null }) });
  open('/');
  const own = within(await section());

  expect(await own.findByText(/^Your last restaurant is being cleared away\./)).toBeVisible();
  expect(own.queryByRole('button', { name: 'Make it' })).toBeNull();
});

test('a suspended one has no way in', async () => {
  serve({
    ...demo,
    [mine]: Response.json({ ...made, restaurant: { ...bistro, status: 'suspended' } }),
  });
  open('/');
  const own = within(await section());

  expect(await own.findByText(/staff suspended it/)).toBeVisible();
  expect(own.queryByRole('button')).toBeNull();
});

test('platform staff see no such section', async () => {
  serve({ ...demo, 'GET /api/platform/auth/session': Response.json(fullSession) });
  open('/');

  expect(await screen.findByRole('link', { name: 'New tenant' }, wait)).toBeVisible();
  expect(screen.queryByRole('region', { name: 'A restaurant of your own' })).toBeNull();
});
