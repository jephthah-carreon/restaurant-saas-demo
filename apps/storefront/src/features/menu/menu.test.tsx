import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const chicago = {
  slug: 'chicago',
  name: 'Harbor Grill Chicago',
  timeZone: 'America/Chicago',
  isOpen: true,
  opensAt: null as string | null,
};
const austin = { ...chicago, slug: 'austin', name: 'Harbor Grill Austin' };
const burger = {
  id: 'b1',
  name: 'Harbor burger',
  description: 'Two beef patties.',
  price: { amount: 1450, currency: 'USD' },
  dietaryTags: ['containsNuts', 'spicy'],
  image: null,
  isSoldOut: false,
  modifierGroups: [],
};
const soup = { ...burger, id: 's1', name: 'Soup', dietaryTags: [], isSoldOut: true };
const stores = (...list: (typeof chicago)[]) =>
  Response.json({ restaurantName: 'Harbor Grill', stores: list });
const menu = (extra: Record<string, unknown> = {}) =>
  Response.json({
    restaurantName: 'Harbor Grill',
    store: chicago,
    currency: 'USD',
    pricesIncludeTax: false,
    categories: [
      { id: 'c1', name: 'Favorites', itemIds: ['b1'] },
      { id: 'c2', name: 'Mains', itemIds: ['s1', 'b1'] },
    ],
    items: [burger, soup],
    ...extra,
  });
const refused = (status: number) => Response.json({ status }, { status });

/** Opens the app with the API answering by path; an unlisted path answers 404. */
function open(path: string, replies: Record<string, () => Response>) {
  vi.stubGlobal('fetch', (request: Request) =>
    Promise.resolve(
      (
        replies[new URL(request.url).pathname.replace('/api/storefront/', '')] ??
        (() => refused(404))
      )(),
    ),
  );
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return { history, queryClient };
}

test('a restaurant with several stores lists them, and one opens its menu', async () => {
  open('/', {
    stores: () => stores(austin, { ...chicago, isOpen: false, opensAt: '2026-12-23T17:00:00Z' }),
    'austin/menu': () => menu({ store: austin }),
  });

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Choose a store' }, wait),
  ).toBeVisible();
  const [first, second] = screen.getAllByRole('listitem');
  expect(first).toHaveTextContent('Harbor Grill AustinOpen now');
  expect(second).toHaveTextContent(/Closed\. Opens Wednesday 11:00\sAM CST/);

  await userEvent.click(screen.getByRole('link', { name: 'Harbor Grill Austin' }));

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Harbor Grill Austin' }),
  ).toBeVisible();
  expect(await screen.findByRole('link', { name: 'Change store' })).toBeVisible();
});

test('a restaurant with one store goes straight to its menu', async () => {
  const { history } = open('/', { stores: () => stores(chicago), 'chicago/menu': () => menu() });

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Harbor Grill Chicago' }, wait),
  ).toBeVisible();
  expect(history.location.pathname).toBe('/chicago');
  expect(history.length).toBe(1);
  expect(screen.queryByRole('link', { name: 'Change store' })).toBeNull();
});

test('the menu shows its categories, prices, tags and what is sold out', async () => {
  open('/chicago', { stores: () => stores(chicago), 'chicago/menu': () => menu() });

  const mains = within(await screen.findByRole('region', { name: 'Mains' }, wait));
  expect(mains.getAllByRole('heading', { level: 3 }).map((name) => name.textContent)).toEqual([
    'Soup',
    'Harbor burger',
  ]);
  const [soupCard, burgerCard] = mains.getAllByRole('listitem');
  expect(soupCard).toHaveTextContent('Sold out');
  expect(burgerCard).toHaveTextContent('$14.50');
  expect(burgerCard).toHaveTextContent('Contains nuts · Spicy');
  expect(burgerCard).not.toHaveTextContent('Sold out');
  expect(screen.getByRole('link', { name: 'Mains' })).toHaveAttribute('href', '#c2');
  expect(screen.getByText('Open now')).toBeVisible();
});

test('a closed store shows its menu and when it opens', async () => {
  const closed = { ...chicago, isOpen: false, opensAt: '2026-12-23T17:00:00Z' };
  open('/chicago', { 'chicago/menu': () => menu({ store: closed }) });

  expect(await screen.findByRole('status', {}, wait)).toHaveTextContent(
    /^Closed\. Opens Wednesday/,
  );
  expect(screen.getAllByText('Harbor burger')).toHaveLength(2);
});

test('an address without a store links to the list, and one without a restaurant says so', async () => {
  open('/nowhere', {});
  expect(
    await screen.findByRole('heading', { name: "There's no store at this address" }, wait),
  ).toBeVisible();
  expect(screen.getByRole('link', { name: 'See all stores' })).toHaveAttribute('href', '/');

  await userEvent.click(screen.getByRole('link', { name: 'See all stores' }));
  expect(
    await screen.findByRole('heading', { name: "There's no restaurant at this address" }),
  ).toBeVisible();
});

test('a menu that did not load is tried again', async () => {
  let up = false;
  open('/chicago', { 'chicago/menu': () => (up ? menu() : refused(503)) });

  const retry = await screen.findByRole('button', { name: 'Try again' }, wait);
  up = true;
  await userEvent.click(retry);

  expect(
    await screen.findByRole('heading', { level: 1, name: 'Harbor Grill Chicago' }),
  ).toBeVisible();
});

test('a failed refresh keeps the menu, and a store that is gone does not', async () => {
  let status = 200;
  const { queryClient } = open('/chicago', {
    'chicago/menu': () => (status === 200 ? menu() : refused(status)),
  });
  await screen.findByRole('heading', { level: 1, name: 'Harbor Grill Chicago' }, wait);

  status = 503;
  await act(() => queryClient.refetchQueries({ queryKey: ['menu'] }));
  expect(screen.getByRole('heading', { level: 1, name: 'Harbor Grill Chicago' })).toBeVisible();

  status = 404;
  await act(() => queryClient.refetchQueries({ queryKey: ['menu'] }));
  await waitFor(() =>
    expect(screen.getByRole('heading', { name: "There's no store at this address" })).toBeVisible(),
  );
});
