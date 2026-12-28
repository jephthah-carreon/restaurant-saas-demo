import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, onTestFinished, test, vi } from 'vitest';
import { open, owner, problem, serve } from '../../test/serve';

const me = {
  ...owner,
  role: { ...owner.role, name: 'Analyst' },
  permissions: ['performance.run', 'reports.read'],
};

const database = {
  server: 'SQL Server 2025',
  edition: 'Express Edition',
  orders: 1_000_000,
  summariesBuiltAt: '2026-12-26T01:00:00Z',
};

const way = (name: string, medianMs: number, changes = {}) => ({
  way: name,
  medianMs,
  runsMs: [medianMs, medianMs, medianMs],
  pagesRead: 382_737,
  rowsRead: 1_096_000,
  rows: 365,
  rowsThatDiffer: 0,
  ...changes,
});

const ways = [
  way('orders', 13_594),
  way('columnstore', 13_100),
  way('summaries', 68, { pagesRead: 320, rowsRead: 2_190 }),
];

const none = {
  state: 'none',
  step: 0,
  steps: 12,
  measured: [],
  result: null,
  keptUntil: null as string | null,
};
const running = { ...none, state: 'running', step: 5, measured: [ways[0]] };
const done = {
  ...none,
  state: 'done',
  step: 12,
  measured: ways,
  result: {
    from: '2025-12-25',
    to: '2026-12-24',
    measuredAt: '2026-12-26T01:00:00Z',
    ways,
    database,
  },
};
const withWays = (changed: typeof ways) => ({ ...done, result: { ...done.result, ways: changed } });

const path = '/api/backoffice/performance';
const json = (body: unknown, status = 200) => Response.json(body, { status });

function show(comparison: Response | Response[], extra = {}, at = '/manage/performance') {
  const sent = serve({
    'GET /api/backoffice/me': json(me),
    [`GET ${path}`]: json(database),
    [`GET ${path}/comparison`]: comparison,
    ...extra,
  });
  open(at);
  return sent;
}

const row = async (name: string) =>
  within(await screen.findByRole('table', { name: 'What each way took' })).getByRole('row', {
    name: new RegExp(`^${name}`),
  });

test('an analyst starts a run and sees each way arrive, then how much faster the summaries are', async () => {
  const sent = show([json(none), json(none), json(none), json(running), json(done)], {
    [`POST ${path}/comparison`]: json({ ...running, step: 0, measured: [] }, 202),
  });
  const user = userEvent.setup();

  expect(await screen.findByText(/1,000,000 orders/)).toHaveTextContent(
    'SQL Server 2025 Express Edition',
  );
  await user.selectOptions(await screen.findByLabelText('Report'), 'Taxes');
  await user.selectOptions(screen.getByLabelText('Period'), 'Three years');
  const run = screen.getByRole('button', { name: 'Run the comparison' });
  run.focus();
  await user.keyboard('{Enter}');

  expect(await screen.findByRole('progressbar', { name: 'Steps done' })).toBeVisible();
  expect(run).toHaveAttribute('aria-disabled', 'true');
  expect(run).toHaveFocus();
  expect(await screen.findByRole('cell', { name: '13,594 ms' }, { timeout: 5000 })).toBeVisible();
  expect(await row('Summary tables')).toHaveTextContent('Waiting');

  expect(
    await screen.findByText('The summary tables are 200 times faster.', undefined, {
      timeout: 5000,
    }),
  ).toBeVisible();
  expect(sent.find(({ method }) => method === 'POST')?.body).toEqual({ report: 'taxes', years: 3 });
  expect(await row('Summary tables')).toHaveTextContent(/68 ms.*320.*2,190.*200 times faster/);
  expect(await row('Orders, with columnstore')).toHaveTextContent('About the same');
  expect(screen.getByText(/to the cent/)).toHaveTextContent(
    'All three ways give the same 365 rows, to the cent.',
  );
  expect(screen.getByRole('link', { name: /with and without row-level security/ })).toHaveAttribute(
    'href',
    expect.stringContaining('/docs/benchmarks.md'),
  );
  expect(screen.getByText(/^Measured/)).toHaveTextContent(/warm.*SQL Server 2025 Express Edition/);
});

test('the report and the years are in the address', async () => {
  show(json(done), {}, '/manage/performance?report=taxes&years=3');

  expect(await screen.findByLabelText('Report')).toHaveDisplayValue('Taxes');
  expect(screen.getByLabelText('Period')).toHaveDisplayValue('Three years');
});

test('it says so when a way is slower and when the summaries are no faster', async () => {
  show(json(withWays([way('orders', 100), way('columnstore', 350), way('summaries', 105)])));

  expect(await row('Orders, with columnstore')).toHaveTextContent('3.5 times slower');
  expect(screen.getByText('The summary tables aren’t faster here.')).toBeVisible();
});

test('rows that differ are an alert', async () => {
  show(json(withWays([ways[0]!, ways[1]!, { ...ways[2]!, rowsThatDiffer: 2 }])));

  expect(await screen.findByRole('alert')).toHaveTextContent(
    'The ways don’t agree: 2 rows from the summary tables differ from the orders.',
  );
  expect(screen.queryByText(/to the cent/)).toBeNull();
});

test('another run in progress and a run too soon are said, and the last result stays', async () => {
  show(json(done), {
    [`POST ${path}/comparison`]: [
      problem(409, 'performance.running'),
      problem(429, 'request.rate_limited'),
    ],
  });
  const user = userEvent.setup();
  const run = await screen.findByRole('button', { name: 'Run the comparison' });

  await user.click(run);
  expect(
    await screen.findByText('Another run is in progress. Try again in a minute.'),
  ).toBeVisible();
  await user.click(run);
  expect(
    await screen.findByText('You just started a run. Try again in a few seconds.'),
  ).toBeVisible();
  expect(await row('Summary tables')).toHaveTextContent('68 ms');

  await user.selectOptions(screen.getByLabelText('Period'), 'Three years');
  expect(screen.queryByText(/just started a run/)).toBeNull();
});

test('a run that gives the last result again says why, and from when there is a new one', async () => {
  const kept = { ...done, keptUntil: '2026-12-26T01:30:00Z' };
  show(json(kept), { [`POST ${path}/comparison`]: json(kept) });
  const user = userEvent.setup();

  const run = await screen.findByRole('button', { name: 'Run the comparison' });
  expect(await row('Summary tables')).toBeVisible();
  expect(screen.queryByText(/not measured again/)).toBeNull();
  await user.click(run);

  expect(await screen.findByText(/not measured again/)).toHaveTextContent(
    /^This was run less than half an hour ago, so it is not measured again\. The next run can start .*30/,
  );
  await user.selectOptions(screen.getByLabelText('Period'), 'Three years');
  expect(screen.queryByText(/not measured again/)).toBeNull();
});

test('after somebody else ran it, the time of the next run is the new one', async () => {
  const kept = { ...done, keptUntil: '2026-12-26T01:30:00Z' };
  show([json(kept), json({ ...done, keptUntil: '2026-12-26T02:45:00Z' })], {
    [`POST ${path}/comparison`]: json(kept),
  });
  await userEvent.click(await screen.findByRole('button', { name: 'Run the comparison' }));
  expect(await screen.findByText(/not measured again/)).toHaveTextContent(/start at .*30/);

  vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + 60_000 });
  onTestFinished(() => void vi.useRealTimers());
  window.dispatchEvent(new Event('visibilitychange'));

  await waitFor(() =>
    expect(screen.getByText(/not measured again/)).toHaveTextContent(/start at .*45/),
  );
});

test('a result stays when a newer one cannot be read', async () => {
  show([json(done), problem(500, 'server.error')]);
  expect(await row('Summary tables')).toBeVisible();

  vi.useFakeTimers({ toFake: ['Date'], now: Date.now() + 60_000 });
  onTestFinished(() => void vi.useRealTimers());
  window.dispatchEvent(new Event('visibilitychange'));

  expect(
    await screen.findByText('Couldn’t check for a newer run.', undefined, { timeout: 10_000 }),
  ).toBeVisible();
  expect(await row('Summary tables')).toBeVisible();
});

test('an answer from before the start does not hide the run', async () => {
  let answerFirst: (answer: Response) => void = () => undefined;
  const first = new Promise<Response>((resolve) => (answerFirst = resolve));
  let reads = 0;
  serve({
    'GET /api/backoffice/me': json(me),
    [`GET ${path}`]: json(database),
    [`GET ${path}/comparison`]: () => (reads++ === 0 ? first : json(running)),
    [`POST ${path}/comparison`]: json({ ...running, step: 0, measured: [] }, 202),
  });
  open('/manage/performance');

  await userEvent.click(await screen.findByRole('button', { name: 'Run the comparison' }));
  expect(await screen.findByRole('progressbar')).toBeVisible();
  answerFirst(json(none));
  await new Promise((resolve) => setTimeout(resolve, 50));

  expect(screen.getByRole('progressbar')).toBeVisible();
});

test('a run that can no longer be followed says so', async () => {
  show([json(running), problem(500, 'server.error')]);

  expect(
    await screen.findByText('Couldn’t read how the run is going. Trying again.', undefined, {
      timeout: 10_000,
    }),
  ).toBeVisible();
  expect(screen.getByRole('progressbar')).toBeVisible();
});

test('the figures of an earlier run are marked when the last one stopped', async () => {
  show(json({ ...done, state: 'timedOut' }));

  expect(await screen.findByText('These figures are from the run before.')).toBeVisible();
});

test('an address with something else in it shows the first report', async () => {
  show(json(done), {}, '/manage/performance?report=toString&years=7');

  expect(await screen.findByLabelText('Report')).toHaveDisplayValue('Sales by day');
  expect(screen.getByLabelText('Period')).toHaveDisplayValue('One year');
});

test.each([
  ['timedOut', 'A query took longer than 60 seconds, so the run stopped.'],
  ['failed', 'The run failed. Try again.'],
])('a run that ended as %s says why', async (state, text) => {
  show(json({ ...none, state }));

  expect(await screen.findByText(text)).toBeVisible();
});

test('a read that fails can be tried again', async () => {
  show([problem(500, 'server.error'), problem(500, 'server.error'), json(done)]);
  const user = userEvent.setup();

  expect(
    await screen.findByText(
      'The last run didn’t load. Check your connection and try again.',
      undefined,
      {
        timeout: 5000,
      },
    ),
  ).toBeVisible();
  await user.click(await screen.findByRole('button', { name: 'Try again' }, { timeout: 5000 }));

  expect(await row('Summary tables')).toBeVisible();
});

test('without the permission there is no link and no page', async () => {
  serve({ 'GET /api/backoffice/me': json({ ...me, permissions: ['menus.read'] }) });
  open('/manage/performance');

  expect(await screen.findByRole('heading', { name: /access/i })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Performance' })).toBeNull();
});
