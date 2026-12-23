import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

interface Watch {
  storeSlug: string | null;
  onChange: () => void;
  stopped: boolean;
}

const live = vi.hoisted((): { watches: Watch[] } => ({ watches: [] }));

vi.mock('../../lib/realtime/live-menu', () => ({
  watchMenu: (storeSlug: string | null, onChange: () => void) => {
    const watch = { storeSlug, onChange, stopped: false };
    live.watches.push(watch);
    return () => (watch.stopped = true);
  },
}));

const wait = { timeout: 10_000 };
const open = () => live.watches.filter((watch) => !watch.stopped);

beforeEach(() => {
  live.watches = [];
});
afterEach(() => vi.unstubAllGlobals());

function show(path: string) {
  const asked: string[] = [];
  vi.stubGlobal('fetch', (request: Request) => {
    asked.push(new URL(request.url).pathname);
    return Promise.resolve(new Response(null, { status: 404 }));
  });
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return { asked, history };
}

test('a changed store is read again, on the page that shows it', async () => {
  const { asked } = show('/chicago');
  await waitFor(() => expect(open().map((watch) => watch.storeSlug)).toEqual(['chicago']), wait);
  await waitFor(() => expect(asked).toContain('/api/storefront/chicago/menu'), wait);
  asked.length = 0;

  act(() => open()[0]?.onChange());

  await waitFor(() => expect(asked).toContain('/api/storefront/chicago/menu'), wait);
});

test('it keeps watching the store from its menu to the cart, and the stores on their list', async () => {
  const { history } = show('/chicago');
  await waitFor(() => expect(open()).toHaveLength(1), wait);

  act(() => history.push('/chicago/cart'));
  await waitFor(() => expect(history.location.pathname).toBe('/chicago/cart'));
  await screen.findByRole('heading', undefined, wait);
  expect(live.watches).toHaveLength(1);

  act(() => history.push('/'));
  await waitFor(() => expect(open().map((watch) => watch.storeSlug)).toEqual([null]), wait);
});
