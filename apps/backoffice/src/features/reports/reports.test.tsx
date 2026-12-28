import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, expect, test, vi } from 'vitest';
import { figures, money, nothing } from '../../test/reports';
import { austin, open, owner, problem, serve } from '../../test/serve';

const me = { ...owner, permissions: ['reports.read'] };

const period = { from: '2026-12-01', to: '2026-12-02', changesUpTo: new Date().toISOString() };

const byDay = {
  ...period,
  currencies: [
    {
      currency: 'USD',
      total: figures(120_000, 40),
      days: [
        { day: '2026-12-01', figures: figures(120_000, 40) },
        { day: '2026-12-02', figures: nothing },
      ],
    },
  ],
};

const amounts = (net: number, sold: number) => ({
  sold,
  returned: 1,
  grossSales: money(net + 700),
  discounts: money(500),
  refunds: money(200),
  netSales: money(net),
});

const products = {
  ...period,
  currencies: [
    {
      currency: 'USD',
      total: amounts(60_000, 32),
      products: [
        { menuItemId: 'm1', name: 'Ribeye', amounts: amounts(48_000, 12) },
        { menuItemId: 'm2', name: 'Fries', amounts: amounts(12_000, 20) },
      ],
    },
  ],
};

const tax = (code: string, name: string, rate: number, collected: number) => ({
  code,
  name,
  rate,
  taxableSales: money(100_000),
  collected: money(collected),
  refunded: money(100),
  left: money(collected - 100),
});

const usdTaxes = {
  currency: 'USD',
  collected: money(8_250),
  refunded: money(200),
  left: money(8_050),
  taxes: [tax('TX_STATE', 'State tax', 0.0625, 6_250), tax('TX_CITY', 'City tax', 0.02, 2_000)],
};

const taxes = { ...period, currencies: [usdTaxes] };

const reason = (name: 'late' | 'quality', count: number, items: number) => ({
  reason: name,
  count,
  items: money(items),
  fees: money(100),
  tax: money(50),
  tips: money(0),
  total: money(items + 150),
});

const usdRefunds = {
  currency: 'USD',
  refunded: money(3_300),
  refunds: [reason('late', 2, 2_000), reason('quality', 1, 1_000)],
  discounted: money(900),
  discounts: [
    { kind: 'promoCode', code: 'TEN', count: 3, amount: money(500) },
    { kind: 'comp', code: null, count: 1, amount: money(400) },
  ],
};

const refunds = { ...period, currencies: [usdRefunds] };

function openReport(path: string, changes: Record<string, unknown> = {}) {
  const asked: string[] = [];
  const answer = (name: string, body: unknown) => ({
    [`GET /api/backoffice/reports/${name}`]: (request: Request) => {
      const { pathname, search } = new URL(request.url);
      asked.push(pathname.split('/').at(-1)! + search);
      const reply = changes[name] ?? body;
      return reply instanceof Response ? reply.clone() : Response.json(reply);
    },
  });
  serve({
    'GET /api/backoffice/me': Response.json(me),
    ...answer('sales-by-day', byDay),
    ...answer('products', products),
    ...answer('taxes', taxes),
    ...answer('refunds', refunds),
  });
  return { asked, ...open(`/manage/reports${path}`) };
}

const rowsOf = async (table: string) =>
  within(await screen.findByRole('table', { name: table }))
    .getAllByRole('row')
    .map((row) =>
      [...row.querySelectorAll('th, td')].map(({ textContent }) => textContent).join(' | '),
    );

beforeEach(() => localStorage.clear());

test('sales by day have a row for each day and their total', async () => {
  const { asked } = openReport('?period=thisMonth');

  expect(await rowsOf('Sales by day')).toEqual([
    'Day | Orders | Gross sales | Discounts | Refunds | Net sales | Tax | Tips | Fees | Total collected',
    'Tue, Dec 1, 2026 | 40 | $1,207.00 | $5.00 | $2.00 | $1,200.00 | $8.25 | $3.00 | $1.50 | $1,212.75',
    'Wed, Dec 2, 2026 | 0 | $0.00 | $0.00 | $0.00 | $0.00 | $0.00 | $0.00 | $0.00 | $0.00',
    'Total | 40 | $1,207.00 | $5.00 | $2.00 | $1,200.00 | $8.25 | $3.00 | $1.50 | $1,212.75',
  ]);
  expect(screen.getByText('Dec 1, 2026 to Dec 2, 2026')).toBeVisible();
  expect(screen.getByText(/^Includes changes up to/)).toBeVisible();
  expect(asked).toEqual(['sales-by-day?period=thisMonth']);
});

test('products have what was sold and given back, and their total', async () => {
  openReport('/products');

  expect(await rowsOf('Sales by product')).toEqual([
    'Product | Sold | Returned | Gross sales | Discounts | Refunds | Net sales',
    'Ribeye | 12 | 1 | $487.00 | $5.00 | $2.00 | $480.00',
    'Fries | 20 | 1 | $127.00 | $5.00 | $2.00 | $120.00',
    'Total | 32 | 1 | $607.00 | $5.00 | $2.00 | $600.00',
  ]);
});

test('products can count combos whole', async () => {
  const { asked } = openReport('/products');
  await rowsOf('Sales by product');

  await userEvent.selectOptions(screen.getByLabelText('Combos'), 'As one product');

  await waitFor(() => expect(asked).toEqual(['products?combos=parts', 'products?combos=whole']));
  expect(screen.getByText('Combos are counted as one product.')).toBeInTheDocument();
});

test('the way combos are counted stays through another period and report', async () => {
  const { asked, history } = openReport('/products?combos=whole');
  await rowsOf('Sales by product');

  await userEvent.selectOptions(screen.getByLabelText('Period'), 'Last month');
  await waitFor(() => expect(asked.at(-1)).toBe('products?period=lastMonth&combos=whole'));
  await userEvent.click(screen.getByRole('link', { name: 'Taxes' }));
  await rowsOf('Taxes');
  await userEvent.click(screen.getByRole('link', { name: 'Products' }));
  await rowsOf('Sales by product');

  expect(screen.getByLabelText('Combos')).toHaveValue('whole');
  expect(history.location.search).toBe('?period=lastMonth&combos=whole');
  expect(asked).toContain('taxes?period=lastMonth');
});

test('taxes have their rate, and only the taxes themselves are added up', async () => {
  openReport('/taxes');

  expect(await rowsOf('Taxes')).toEqual([
    'Tax | Taxable sales | Collected | Given back | Left',
    'State tax 6.25% | $1,000.00 | $62.50 | $1.00 | $61.50',
    'City tax 2% | $1,000.00 | $20.00 | $1.00 | $19.00',
    'Total | – | $82.50 | $2.00 | $80.50',
  ]);
});

test('refunds go by reason, and discounts by code or staff', async () => {
  openReport('/refunds');

  expect(await rowsOf('Refunds by reason')).toEqual([
    'Reason | Times | Items | Fees | Tax | Tips | Total',
    'Late | 2 | $20.00 | $1.00 | $0.50 | $0.00 | $21.50',
    'Quality | 1 | $10.00 | $1.00 | $0.50 | $0.00 | $11.50',
    'Total | 3 | $30.00 | $2.00 | $1.00 | $0.00 | $33.00',
  ]);
  expect(await rowsOf('Discounts')).toEqual([
    'Discount | Times | Amount',
    'Code TEN | 3 | $5.00',
    'Given by staff | 1 | $4.00',
    'Total | 4 | $9.00',
  ]);
});

test('another report keeps the period, and another period keeps the report', async () => {
  const { asked, history } = openReport('?period=lastMonth');
  await rowsOf('Sales by day');

  const reports = within(screen.getByRole('navigation', { name: 'Reports' }));
  expect(reports.getByRole('link', { name: 'Sales by day' })).toHaveAttribute(
    'aria-current',
    'page',
  );
  await userEvent.click(reports.getByRole('link', { name: 'Taxes' }));
  await rowsOf('Taxes');
  expect(history.location.href).toBe('/manage/reports/taxes?period=lastMonth');
  expect(reports.getByRole('link', { name: 'Sales by day' })).not.toHaveAttribute('aria-current');

  await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Period' }), 'Last 7 days');
  await waitFor(() => expect(history.location.href).toBe('/manage/reports/taxes?period=last7Days'));
  await waitFor(() => expect(asked.at(-1)).toBe('taxes?period=last7Days'));

  const breadcrumb = within(screen.getByRole('navigation', { name: 'Breadcrumb' }));
  expect(breadcrumb.getByRole('link', { name: 'Reports' })).toHaveAttribute(
    'href',
    '/manage/reports?period=last7Days',
  );
  expect(breadcrumb.getByRole('link', { name: 'Home' })).toHaveAttribute('href', '/manage/');
});

test('days that have not started yet have no rows, and the page says so', async () => {
  openReport('', {
    'sales-by-day': {
      ...period,
      currencies: [{ currency: 'USD', total: nothing, days: [] }],
    },
  });

  expect(await screen.findByText('None of these days has started yet.')).toBeVisible();
});

test('a period without refunds or discounts says so', async () => {
  openReport('/refunds', {
    refunds: { ...period, currencies: [{ ...usdRefunds, refunds: [], discounts: [] }] },
  });

  expect(await screen.findByText('No money went back in this period.')).toBeVisible();
  expect(screen.getByText('No discounts were given in this period.')).toBeVisible();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test.each([
  ['/products', 'products', 'Nothing was sold in this period.'],
  ['/taxes', 'taxes', 'No tax was charged in this period.'],
])('%s without anything sold says so', async (path, name, text) => {
  openReport(path, { [name]: { ...period, currencies: [] } });

  expect(await screen.findByText(text)).toBeVisible();
});

test('each of two currencies has its own table', async () => {
  openReport('/taxes', {
    taxes: { ...period, currencies: [{ ...usdTaxes, currency: 'AUD' }, usdTaxes] },
  });

  expect(await rowsOf('Taxes in AUD')).toHaveLength(4);
  expect(await rowsOf('Taxes in USD')).toHaveLength(4);
});

test('a report can be printed, and says whose it is on paper', async () => {
  const print = vi.spyOn(window, 'print').mockImplementation(() => undefined);
  openReport('');
  await rowsOf('Sales by day');

  expect(screen.getByText(`${me.restaurant}, all stores`)).toBeInTheDocument();
  await userEvent.click(screen.getByRole('button', { name: 'Print' }));
  expect(print).toHaveBeenCalledOnce();
});

test('a report that does not load can be tried again', async () => {
  openReport('', { 'sales-by-day': problem(500, 'server.error') });

  expect(
    await screen.findByRole('button', { name: 'Try again' }, { timeout: 8_000 }),
  ).toBeVisible();
}, 12_000);

test('a report that is refused for being busy says so', async () => {
  openReport('/refunds', { refunds: problem(429, 'request.rate_limited') });

  expect(
    await screen.findByText(
      'Too many reports were read just now. Try again in a minute.',
      undefined,
      { timeout: 8_000 },
    ),
  ).toBeVisible();
}, 12_000);

test.each([
  ['', 'Sales by day', 'sales-by-day'],
  ['/products', 'Sales by product', 'products'],
  ['/taxes', 'Taxes', 'taxes'],
  ['/refunds', 'Refunds by reason', 'refunds'],
])('the report at "%s" is about the store of the switcher', async (path, table, name) => {
  const { asked } = openReport(path);
  await rowsOf(table);

  await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Store' }), 'Austin');

  await waitFor(() => expect(asked.at(-1)).toMatch(`${name}?`));
  expect(new URLSearchParams(asked.at(-1)!.split('?')[1]).get('stores')).toBe(austin.id);
});

test('a rate keeps all four of its decimals', async () => {
  openReport('/taxes', {
    taxes: {
      ...period,
      currencies: [{ ...usdTaxes, taxes: [tax('TX_STATE', 'State tax', 0.083125, 6_250)] }],
    },
  });

  expect((await rowsOf('Taxes')).join('\n')).toContain('8.3125%');
});

test('without the permission there is no report, nor a way to it', async () => {
  serve({ 'GET /api/backoffice/me': Response.json({ ...owner, permissions: [] }) });
  open('/manage/reports');

  const menu = within(await screen.findByRole('navigation', { name: 'Back office' }));
  expect(menu.getByRole('link', { name: 'Home' })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument();
  expect(screen.queryByRole('navigation', { name: 'Reports' })).not.toBeInTheDocument();
});
