import { createMemoryHistory } from '@tanstack/react-router';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { createAppRouter } from '../../router';
import { createQueryClient } from '../../shared/api';

interface Watch {
  token: string;
  onChange: () => void;
  stopped: boolean;
}

const live = vi.hoisted((): { watches: Watch[] } => ({ watches: [] }));

vi.mock('../../lib/realtime/live-order', () => ({
  watchOrder: (token: string, onChange: () => void) => {
    const watch = { token, onChange, stopped: false };
    live.watches.push(watch);
    return () => (watch.stopped = true);
  },
}));

const wait = { timeout: 10_000 };
const usd = (amount: number) => ({ amount, currency: 'USD' });
const step = (status: string, minute: number) => ({
  status,
  at: `2027-01-04T18:0${minute}:00+00:00`,
});
const line = (extra: object) => ({
  id: 'l1',
  kind: 'item',
  parentLineId: null,
  name: 'Soup',
  quantity: 2,
  options: [],
  total: usd(1200),
  ...extra,
});
const paid = {
  restaurantName: 'Harbor Grill',
  store: { slug: 'chicago', name: 'Harbor Grill Chicago', timeZone: 'America/Chicago' },
  number: 7,
  type: 'pickup',
  status: 'paid',
  pickupAt: null as string | null,
  steps: [step('awaitingPayment', 0), step('paid', 1)],
  lines: [line({ options: ['Large'] })],
  subtotal: usd(1200),
  discount: usd(0),
  staffDiscount: usd(0),
  refunded: usd(0),
  taxes: [{ name: 'Sales tax', amount: usd(99) }],
  pricesIncludeTax: false,
  tip: usd(0),
  total: usd(1299),
  receipt: {
    title: 'Receipt',
    taxIdLabel: null as string | null,
    taxId: null as string | null,
  } as object | null,
};

let answer: () => Response;
let asked: { token: string }[];

beforeEach(() => {
  live.watches = [];
  asked = [];
  answer = () => Response.json(paid);
  document.cookie = '__Host-XSRF-TOKEN=token; Secure; Path=/';
});
afterEach(() => vi.unstubAllGlobals());

const watching = () => live.watches.filter((watch) => !watch.stopped);
const heading = (name: string) => screen.findByRole('heading', { level: 1, name }, wait);

function open(path = '/orders#token=abc') {
  const urls: string[] = [];
  vi.stubGlobal('fetch', async (request: Request) => {
    urls.push(request.url);
    if (request.url.endsWith('/api/storefront/orders/tracking')) {
      asked.push((await request.json()) as { token: string });
      return answer();
    }

    return new Response(null, { status: 404 });
  });
  const queryClient = createQueryClient();
  const history = createMemoryHistory({ initialEntries: [path] });
  render(<App queryClient={queryClient} router={createAppRouter(queryClient, history)} />);
  return { urls };
}

test('the link shows the order, its steps on the store’s clock and what it cost', async () => {
  const { urls } = open();

  await heading('Order 7 is placed');
  expect(asked).toEqual([{ token: 'abc' }]);
  expect(urls.join()).not.toContain('abc');
  const steps = within(screen.getByRole('list', { name: 'Steps' })).getAllByRole('listitem');
  expect(steps.map((item) => item.textContent)).toEqual(['Ordered12:00 PM', 'Paid12:01 PM']);
  expect(screen.getByText('2 × Soup')).toBeVisible();
  expect(screen.getByText('Large')).toBeVisible();
  expect(screen.getByText('Sales tax')).toBeVisible();
  expect(screen.getByText('$12.99')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Back to the menu' })).toHaveAttribute(
    'href',
    '/chicago',
  );
});

test('a paid order is a receipt with the store’s tax number, and it prints', async () => {
  const user = userEvent.setup();
  const print = vi.fn();
  vi.stubGlobal('print', print);
  answer = () =>
    Response.json({
      ...paid,
      steps: [{ status: 'awaitingPayment', at: '2027-01-05T03:00:00+00:00' }, step('paid', 1)],
      taxes: [{ name: 'GST', amount: usd(109) }],
      pricesIncludeTax: true,
      receipt: { title: 'Tax invoice', taxIdLabel: 'ABN', taxId: '12 345 678 901' },
    });
  open();

  const receipt = within(await screen.findByRole('region', { name: 'Tax invoice' }, wait));
  expect(receipt.getByText('ABN').nextSibling).toHaveTextContent('12 345 678 901');
  expect(receipt.getByText('Order').nextSibling).toHaveTextContent('7');
  // 3 AM in London is still the day before at the store.
  expect(receipt.getByText('Date').nextSibling).toHaveTextContent('January 4, 2027');
  expect(receipt.getByText('Includes GST').nextSibling).toHaveTextContent('$1.09');
  await user.click(receipt.getByRole('button', { name: 'Print' }));
  expect(print).toHaveBeenCalledOnce();
});

test('an order that isn’t paid is no receipt', async () => {
  answer = () => Response.json({ ...paid, status: 'awaitingPayment', receipt: null });
  open();

  await screen.findByRole('region', { name: 'Your order' }, wait);
  expect(screen.queryByRole('button', { name: 'Print' })).toBeNull();
});

test('it changes as the store works on it, and stops asking once it is done', async () => {
  open();
  await heading('Order 7 is placed');
  await waitFor(() => expect(watching().map(({ token }) => token)).toEqual(['abc']), wait);

  answer = () =>
    Response.json({ ...paid, status: 'ready', steps: [...paid.steps, step('ready', 5)] });
  act(() => watching()[0]?.onChange());
  await heading('Order 7 is ready');
  expect(screen.getByRole('status')).toHaveTextContent('Come and pick it up.');
  expect(watching()).toHaveLength(1);

  answer = () => Response.json({ ...paid, status: 'completed' });
  act(() => watching()[0]?.onChange());
  await heading('Order 7 is complete');
  await waitFor(() => expect(watching()).toEqual([]));
});

test.each(['/orders', '/orders#token=', '/orders#token=wrong'])(
  '%s finds no order, and says what to do',
  async (path) => {
    answer = () => new Response(null, { status: 404 });
    open(path);

    await heading('There’s no order at this link');
    expect(screen.getByRole('link', { name: 'Go to the menu' })).toHaveAttribute('href', '/');
    expect(asked).toHaveLength(path.endsWith('wrong') ? 1 : 0);
    expect(live.watches).toEqual([]);
  },
);

test('leaving for the menu never says there is no order', async () => {
  open();
  await userEvent.click(await screen.findByRole('link', { name: 'Back to the menu' }, wait));
  const seen: string[] = [document.body.textContent];
  const observer = new MutationObserver(() => seen.push(document.body.textContent));
  observer.observe(document.body, { childList: true, subtree: true });
  await waitFor(() => expect(screen.queryByText('Back to the menu')).toBeNull(), wait);
  observer.disconnect();

  expect(seen.filter((text) => text.includes('no order at this link'))).toEqual([]);
});

test('a page that did not load can be tried again', async () => {
  answer = () => new Response(null, { status: 429 });
  open();
  await heading("This page didn't load");

  answer = () => Response.json(paid);
  await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
  await heading('Order 7 is placed');
});

test('an order already shown stays when it can’t be read again', async () => {
  open();
  await heading('Order 7 is placed');
  await waitFor(() => expect(watching()).toHaveLength(1), wait);
  answer = () => new Response(null, { status: 429 });
  act(() => watching()[0]?.onChange());
  await waitFor(() => expect(asked).toHaveLength(2));

  expect(await screen.findByText(/may be out of date/)).toBeVisible();
  expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Order 7 is placed');
});

test('money that goes back is shown under the total, and a cancelled order says so', async () => {
  answer = () => Response.json({ ...paid, status: 'cancelled', refunded: usd(1678) });
  open();

  await heading('Order 7 is cancelled');
  expect(screen.getByText(/won’t make it, and your money goes back/)).toBeVisible();
  expect(screen.getByText(/^\$16.78 goes back to you/)).toBeVisible();
});

test('an order that keeps its money says nothing about refunds', async () => {
  open();

  await heading('Order 7 is placed');
  expect(screen.queryByText(/goes back/)).not.toBeInTheDocument();
});

test('fees, a discount, a tip, included tax and a combo’s parts are all shown', async () => {
  answer = () =>
    Response.json({
      ...paid,
      type: 'delivery',
      status: 'outForDelivery',
      store: { ...paid.store, slug: null },
      pricesIncludeTax: true,
      discount: usd(200),
      staffDiscount: usd(50),
      tip: usd(300),
      lines: [
        line({ id: 'c1', kind: 'combo', name: 'Lunch deal', quantity: 1 }),
        line({ id: 'c2', kind: 'comboPart', parentLineId: 'c1', name: 'Tea', quantity: 1 }),
        line({ id: 'f1', kind: 'deliveryFee', name: 'Delivery fee', total: usd(499) }),
      ],
    });
  open();

  await heading('Order 7 is on its way');
  expect(screen.getByText('1 × Tea')).toBeVisible();
  expect(screen.getByText('Includes Sales tax')).toBeVisible();
  expect(screen.getByText('-$1.50')).toBeVisible();
  expect(screen.getByText('Discount from the store')).toBeVisible();
  expect(screen.getByText('-$0.50')).toBeVisible();
  expect(screen.getByText('$3.00')).toBeVisible();
  expect(screen.getByText('$4.99')).toBeVisible();
  expect(screen.queryByText(/Delivery fee ×|× Delivery fee/)).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Back to the menu' })).not.toBeInTheDocument();
});

test('someone who just paid is not asked to pay again before the payment is known', async () => {
  answer = () => Response.json({ ...paid, status: 'awaitingPayment', steps: [paid.steps[0]] });
  open();

  await heading('Order 7 is waiting for your payment to arrive');
  expect(screen.getByRole('status')).toHaveTextContent(/You don’t need to pay again/);
  expect(screen.queryByText('Not paid.')).not.toBeInTheDocument();

  answer = () => Response.json(paid);
  await waitFor(() => expect(watching()).toHaveLength(1), wait);
  act(() => watching()[0]?.onChange());
  await heading('Order 7 is placed');
});

test('a chosen pickup time is shown on the store’s clock', async () => {
  answer = () => Response.json({ ...paid, pickupAt: '2027-01-04T19:30:00+00:00' });
  open();

  await heading('Order 7 is placed');
  expect(screen.getByText('Pickup at 1:30 PM')).toBeVisible();
});
