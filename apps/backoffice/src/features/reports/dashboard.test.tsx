import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test } from 'vitest';
import { dashboard, figures, nothing, sales, topProducts } from '../../test/reports';
import { austin, open, owner, problem, serve } from '../../test/serve';
import { changeText } from './figures';
import { rangeProblem, readPeriod } from './period';

const me = { ...owner, permissions: ['reports.read'] };

/** Opens the page and collects what each read asked for. */
function openDashboard(
  replies: (Response | Promise<Response>)[] = [Response.json(dashboard())],
  path = '/manage/',
  products: Response[] = [Response.json(topProducts())],
) {
  const asked: Record<string, string>[] = [];
  const askedProducts: Record<string, string>[] = [];
  serve({
    'GET /api/backoffice/me': Response.json(me),
    'GET /api/backoffice/reports/dashboard': async (request) => {
      asked.push(Object.fromEntries(new URL(request.url).searchParams));
      return (await (replies.length > 1 ? replies.shift()! : replies[0]!)).clone();
    },
    'GET /api/backoffice/reports/top-products': (request) => {
      askedProducts.push(Object.fromEntries(new URL(request.url).searchParams));
      return (products.length > 1 ? products.shift()! : products[0]!).clone();
    },
  });
  return { asked, askedProducts, ...open(path) };
}

const tile = async (name: string) => {
  const figures = await screen.findByRole('region', { name: 'Key figures' });
  return within(within(figures).getByText(name).closest('div')!);
};
const choose = (name: string) =>
  userEvent.selectOptions(screen.getByRole('combobox', { name: 'Period' }), name);

beforeEach(() => localStorage.clear());

test('the first page shows the sales of today, each figure with its meaning and the week before', async () => {
  const { asked } = openDashboard();

  const net = await tile('Net sales');
  expect(net.getByText('$1,200.00')).toBeVisible();
  expect(net.getByText('▲ Up 20%')).toBeVisible();
  expect(net.getByText('Items sold, less discounts and refunds, without tax.')).toBeVisible();
  expect((await tile('Orders')).getByText('▼ Down 20%')).toBeVisible();
  expect((await tile('Average order')).getByText('$30.00')).toBeVisible();
  expect(
    screen.getByText('Compared with the same day last week, up to the end of this hour.'),
  ).toBeVisible();
  expect(screen.getByText(/^Includes changes up to \d/)).toBeVisible();
  expect(asked).toEqual([{ compare: 'true' }]);
});

test('the figures add up line by line, with what was taken off below zero', async () => {
  openDashboard();

  const list = within(await screen.findByRole('region', { name: 'How it adds up' }));
  expect(list.getAllByRole('definition').map((line) => line.textContent)).toEqual(
    expect.arrayContaining(['$1,207.00', '-$5.00', '-$2.00', '$1,200.00', '$1,212.75']),
  );
});

test('the chart has a table with the same numbers', async () => {
  openDashboard();
  await userEvent.click(await screen.findByText('Show these numbers as a table'));

  const rows = within(screen.getByRole('table', { name: 'Net sales by hour' })).getAllByRole('row');
  expect(rows.map((row) => row.textContent)).toEqual([
    'WhenNet salesOrders',
    '11:00 AM$900.0030',
    '12:00 PM (a part of it)$300.0010',
  ]);
});

const rowsOf = async (table: string) =>
  within(await screen.findByRole('table', { name: table }))
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.children].map((cell) => cell.textContent));

test('sales are split by where they came from, how they were ordered and the store', async () => {
  openDashboard();

  expect(await rowsOf('Sales by source')).toEqual([
    ['Website', '$900.00', '30', '75%'],
    ['Kiosk', '$300.00', '10', '25%'],
  ]);
  // More went back than was sold, so a share would say nothing.
  expect(await rowsOf('Sales by order type')).toEqual([
    ['Pickup', '$1,300.00', '40', '–'],
    ['Delivery', '-$100.00', '0', '–'],
  ]);
  expect((await rowsOf('Sales by store')).map(([name]) => name)).toEqual(['Austin', 'Chicago']);
});

test('one store is not split by store', async () => {
  openDashboard([
    Response.json(dashboard({ currencies: [sales({ byStore: sales().byStore.slice(0, 1) })] })),
  ]);

  await screen.findByRole('table', { name: 'Sales by source' });
  expect(screen.queryByRole('table', { name: 'Sales by store' })).not.toBeInTheDocument();
});

test('tips, refunds and each tax have their own card', async () => {
  openDashboard();

  const card = async (name: string) => (await screen.findByRole('region', { name })).textContent;
  expect(await card('Tips')).toBe('Tips$3.00Less what was given back');
  expect(await card('Refunds')).toBe('Refunds$2.00For items, without taxMoney went back once');
  expect(await card('Tax')).toBe('Tax$8.25Sales tax 8.25%$8.25');
});

test('the hours of the week start with the first of a trading day and show their sales as text', async () => {
  openDashboard([
    Response.json(dashboard({ trendStep: 'day', from: '2026-12-18', to: '2026-12-24' })),
  ]);

  const rows = await rowsOf('Net sales by hour and weekday');
  // 11 AM to 1 AM, and not the night in between.
  expect([rows.length, rows[0]![0], rows.at(-1)![0]]).toEqual([15, '11 AM', '1 AM']);
  expect(rows[0]).toEqual(['11 AM', '–', '–', '–', '$900', '–', '–', '–']);
  expect(rows.at(-1)![5]).toBe('$200');
});

test('one day has its hours in the chart only', async () => {
  openDashboard();

  await screen.findByRole('table', { name: 'Sales by source' });
  expect(
    screen.queryByRole('table', { name: 'Net sales by hour and weekday' }),
  ).not.toBeInTheDocument();
});

test('top products go by sales or by how many were sold', async () => {
  const { askedProducts } = openDashboard(undefined, '/manage/?period=lastMonth');

  expect(await rowsOf('Top products')).toEqual([
    ['Ribeye', '12', '$480.00'],
    ['Fries', '40', '$200.00'],
  ]);
  await userEvent.selectOptions(screen.getByLabelText('Order by'), 'Number sold, less returned');

  await waitFor(() =>
    expect(askedProducts).toEqual([
      { period: 'lastMonth', by: 'netSales', combos: 'parts' },
      { period: 'lastMonth', by: 'quantity', combos: 'parts' },
    ]),
  );
});

test('top products can count combos whole', async () => {
  const { askedProducts } = openDashboard(undefined, '/manage/?period=lastMonth');
  await rowsOf('Top products');

  expect(screen.getByLabelText('Combos')).toHaveDisplayValue('As the items in them');
  await userEvent.selectOptions(screen.getByLabelText('Combos'), 'As one product');

  await waitFor(() =>
    expect(askedProducts.at(-1)).toEqual({ period: 'lastMonth', by: 'netSales', combos: 'whole' }),
  );
});

test('top products that do not load leave the rest and can be tried again', async () => {
  openDashboard(undefined, '/manage/', [
    problem(500, 'server.error'),
    problem(500, 'server.error'),
    Response.json(topProducts()),
  ]);

  expect(
    await screen.findByText(/top products didn.t load/, undefined, { timeout: 8_000 }),
  ).toBeVisible();
  expect((await tile('Net sales')).getByText('$1,200.00')).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

  expect(await rowsOf('Top products')).toHaveLength(2);
  expect(screen.getByLabelText('Order by')).toHaveFocus();
}, 20_000);

test('an order of the top products that does not load can be changed back', async () => {
  openDashboard(undefined, '/manage/', [
    Response.json(topProducts()),
    problem(500, 'server.error'),
  ]);
  await rowsOf('Top products');

  await userEvent.selectOptions(screen.getByLabelText('Order by'), 'Number sold, less returned');
  await screen.findByText(/top products didn.t load/, undefined, { timeout: 8_000 });
  await userEvent.selectOptions(screen.getByLabelText('Order by'), 'Net sales');

  expect(await rowsOf('Top products')).toHaveLength(2);
}, 20_000);

test('another period asks for it and stays in the address', async () => {
  const { asked, history } = openDashboard();
  await tile('Net sales');

  await choose('Last 7 days');

  await waitFor(() => expect(history.location.href).toBe('/manage/?period=last7Days'));
  await waitFor(() => expect(asked.at(-1)).toEqual({ period: 'last7Days', compare: 'true' }));
  expect(
    await screen.findByText('Compared with the 7 days before, up to the end of this hour.'),
  ).toBeVisible();
});

test('the last numbers stay, marked as being read, until those of another period come', async () => {
  let answer!: (response: Response) => void;
  openDashboard([
    Response.json(dashboard()),
    new Promise<Response>((resolve) => {
      answer = resolve;
    }),
  ]);
  const net = (await tile('Net sales')).getByText('$1,200.00');

  await choose('Yesterday');

  await waitFor(() => expect(net.closest('[aria-busy="true"]')).not.toBeNull());
  expect(screen.getByText('Loading the sales…')).toBeVisible();
  // They belong to the period before, so nothing may call them a comparison of this one.
  expect(screen.queryByText(/ompared with/)).not.toBeInTheDocument();
  answer(Response.json(dashboard({ currencies: [sales({ figures: figures(5_000, 1) })] })));
  await waitFor(() => expect(document.querySelector('[aria-busy="true"]')).toBeNull());
  expect((await tile('Net sales')).getByText('$50.00')).toBeVisible();
});

test('chosen days are asked for when both are right, without a comparison', async () => {
  const { asked, history } = openDashboard([
    Response.json(dashboard()),
    Response.json(
      dashboard({ from: '2026-12-01', to: '2026-12-03', currencies: [sales({ before: null })] }),
    ),
  ]);
  await tile('Net sales');
  await choose('Days you choose');
  expect(asked).toHaveLength(1);

  await userEvent.type(screen.getByLabelText('From'), '2026-12-03');
  await userEvent.type(screen.getByLabelText('To'), '2026-12-01');
  await userEvent.click(screen.getByRole('button', { name: 'Show' }));
  expect(await screen.findByText("The last day can't be before the first.")).toBeVisible();

  await userEvent.clear(screen.getByLabelText('From'));
  await userEvent.type(screen.getByLabelText('From'), '2026-12-01');
  await userEvent.clear(screen.getByLabelText('To'));
  await userEvent.type(screen.getByLabelText('To'), '2026-12-03');
  await userEvent.click(screen.getByRole('button', { name: 'Show' }));

  expect(await screen.findByText('Dec 1, 2026 to Dec 3, 2026')).toBeVisible();
  expect(asked.slice(1)).toEqual([
    { period: 'custom', from: '2026-12-01', to: '2026-12-03', compare: 'false' },
  ]);
  expect(history.location.href).toBe('/manage/?period=custom&from=2026-12-01&to=2026-12-03');
  expect(screen.queryByText(/Compared with/)).not.toBeInTheDocument();
});

test('the store of the switcher is the one that is shown', async () => {
  const { asked } = openDashboard();
  await tile('Net sales');

  await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Store' }), 'Austin');

  await waitFor(() => expect(asked.at(-1)).toEqual({ stores: austin.id, compare: 'true' }));
});

test('a period without sales says so instead of an empty chart', async () => {
  openDashboard([
    Response.json(dashboard({ currencies: [sales({ figures: nothing, before: nothing })] })),
  ]);

  expect(await screen.findByText(/Nothing was sold in this period/)).toBeVisible();
  expect(
    screen.getByText(
      'No sales to compare with: the same day last week, up to the end of this hour.',
    ),
  ).toBeVisible();
  expect((await tile('Net sales')).queryByText(/compare/)).not.toBeInTheDocument();
  expect((await tile('Average order')).getByText('–')).toBeVisible();
  expect(screen.queryByText('Show these numbers as a table')).not.toBeInTheDocument();
});

test('while older days are being added up the page says so and compares nothing', async () => {
  openDashboard([
    Response.json(dashboard({ changesUpTo: null, currencies: [sales({ before: null })] })),
  ]);

  expect(await screen.findByText(/still being added up/)).toBeVisible();
  expect(screen.queryByText(/Compared with/)).not.toBeInTheDocument();
});

test('two currencies stand apart', async () => {
  openDashboard([Response.json(dashboard({ currencies: [sales({ currency: 'AUD' }), sales()] }))]);

  expect(await screen.findByRole('heading', { name: 'In AUD' })).toBeVisible();
  expect(screen.getByRole('heading', { name: 'In USD' })).toBeVisible();
});

test('sales that do not load can be tried again', async () => {
  // The app asks once more by itself.
  openDashboard([
    problem(500, 'server.error'),
    problem(500, 'server.error'),
    Response.json(dashboard()),
  ]);

  const again = await screen.findByRole('button', { name: 'Try again' }, { timeout: 8_000 });
  expect(screen.getByText(/^The sales didn.t load/)).toBeVisible();
  await userEvent.click(again);

  expect((await tile('Net sales')).getByText('$1,200.00')).toBeVisible();
  expect(screen.getByRole('heading', { name: 'Sales' })).toHaveFocus();
}, 15_000);

test('someone without the reports sees the first page without them', async () => {
  serve({ 'GET /api/backoffice/me': Response.json({ ...owner, permissions: [] }) });
  open('/manage/');

  expect(await screen.findByText(/Welcome, Olive Owner/)).toBeVisible();
  expect(screen.queryByRole('heading', { name: 'Sales' })).not.toBeInTheDocument();
});

test.each([
  [{ period: 'lastMonth' }, { period: 'lastMonth' }],
  [{ period: 'today' }, {}],
  [{ period: 'ages' }, {}],
  [{ period: 'lastMonth', from: '2026-01-01' }, { period: 'lastMonth' }],
  [{ period: 'custom', from: '2026-01-01' }, {}],
  [{ period: 'custom', from: '2026-02-30', to: '2026-03-01' }, {}],
  [
    { period: 'custom', from: '2026-01-01', to: '2026-01-31' },
    { period: 'custom', from: '2026-01-01', to: '2026-01-31' },
  ],
])('the address %j means %j', (search, period) => {
  expect(readPeriod(search)).toEqual(period);
});

test('a day that has not come yet cannot be chosen', () => {
  const inDays = (days: number) =>
    new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);

  // Somewhere it is already tomorrow, and the API lets that be asked for.
  expect(rangeProblem(inDays(0), inDays(1))).toBeNull();
  expect(rangeProblem(inDays(0), inDays(3))).toBe("That day hasn't come yet.");
});

test('showing chosen days leaves the focus on the button', async () => {
  openDashboard(undefined, '/manage/?period=custom&from=2026-01-01&to=2026-01-31');
  await tile('Net sales');
  const from = screen.getByLabelText('From');
  const show = screen.getByRole('button', { name: 'Show' });

  await userEvent.clear(from);
  await userEvent.type(from, '2026-01-05');
  await userEvent.click(show);

  await screen.findByDisplayValue('2026-01-05');
  expect(screen.getByRole('button', { name: 'Show' })).toHaveFocus();
});

test('going back while choosing days shows the period of the page again', async () => {
  const { history } = openDashboard(undefined, '/manage/?period=yesterday');
  await tile('Net sales');
  await choose('Last 7 days');
  await waitFor(() => expect(history.location.href).toContain('last7Days'));
  await choose('Days you choose');

  act(() => history.back());

  await waitFor(() => expect(screen.getByLabelText('Period')).toHaveValue('yesterday'));
});

test('up to 366 days can be chosen', () => {
  expect(rangeProblem('2024-01-01', '2024-12-31')).toBeNull();
  expect(rangeProblem('2024-01-01', '2025-01-01')).toBe('Choose up to 366 days.');
});

test.each([
  [120, 100, '▲ Up 20%'],
  [80, 100, '▼ Down 20%'],
  [1001, 1000, 'About the same'],
  [-50, 100, '▼ Down 150%'],
  [50, 0, 'Nothing to compare with'],
  [50, -10, 'Nothing to compare with'],
  [undefined, 100, 'Nothing to compare with'],
])('%s after %s reads as %s', (now, before, text) => {
  expect(changeText(now, before)).toBe(text);
});
