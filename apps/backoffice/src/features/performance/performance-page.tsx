import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef } from 'react';
import { ProblemError } from '../../shared/api';
import { shortDay, shortTime, zonedDateTime } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { StoreProblem } from '../../shared/store-page';
import { ReportTable } from '../reports/report-table';
import {
  comparisonQuery,
  databaseQuery,
  reportNames,
  startComparison,
  type ComparedReport,
  type Comparison,
  type ComparisonSearch,
  type Way,
  type WayFigures,
} from './performance-query';

const wayNames: Record<Way, string> = {
  orders: 'Orders',
  columnstore: 'Orders, with columnstore',
  summaries: 'Summary tables',
};

const columns = ['Read from', 'Time', 'Pages read', 'Rows read', 'Against the orders'];

const whole = new Intl.NumberFormat();
const short = new Intl.NumberFormat(undefined, { maximumSignificantDigits: 2 });

/** One report read in three ways, and what each took (D13.1). */
export function PerformancePage({
  search,
  onSearchChange,
}: {
  search: ComparisonSearch;
  onSearchChange: (search: ComparisonSearch) => void;
}) {
  const { report = 'days', years = 1 } = search;
  const { me } = useSession();
  const heading = useRef<HTMLHeadingElement>(null);
  const { data: database } = useQuery(databaseQuery);
  const { data: comparison, error, isFetching, refetch } = useQuery(comparisonQuery(report, years));
  const queryClient = useQueryClient();
  const start = useMutation({
    mutationFn: startComparison,
    onSuccess: async (started, asked) => {
      const { queryKey } = comparisonQuery(asked.report, asked.years);
      // One asked before the start would say that nothing runs.
      await queryClient.cancelQueries({ queryKey });
      queryClient.setQueryData(queryKey, started);
    },
    networkMode: 'always',
  });
  const isRunning = comparison?.state === 'running';
  const refused =
    start.variables?.report === report && start.variables.years === years ? start.error : null;
  const kept =
    start.data &&
    start.data.state !== 'running' &&
    start.variables.report === report &&
    start.variables.years === years &&
    !isRunning
      ? comparison?.keptUntil
      : null;
  const isLost = error instanceof ProblemError && error.status === 403;

  return (
    <div className="flex max-w-5xl flex-col gap-6">
      <h1 ref={heading} tabIndex={-1} className="text-2xl font-semibold outline-none">
        Performance
      </h1>
      <div className="flex max-w-prose flex-col gap-3">
        <p>
          {me.restaurant} has{' '}
          {database
            ? `${whole.format(database.orders)} orders on ${database.server} ${database.edition}`
            : 'a lot of orders'}
          . Adding them up for every report takes seconds, so the reports read summary tables that a
          background job keeps up to date. This page reads the same report in three ways and
          measures each.
        </p>
        <p className="text-muted-foreground text-sm">
          It is a similar improvement to one I delivered in a previous role, where the median time
          went from 22.7 seconds to 0.84.
        </p>
        <p className="text-sm">
          <a
            href="https://github.com/jephthah-carreon/restaurant-saas-demo/blob/main/docs/benchmarks.md"
            className="underline"
          >
            All measurements, with and without row-level security
          </a>
        </p>
      </div>
      <form
        className="flex flex-wrap items-end gap-4"
        onSubmit={(event) => {
          event.preventDefault();
          start.mutate({ report, years });
        }}
      >
        <Field.Root>
          <Field.Label>Report</Field.Label>
          <Field.Select
            value={report}
            onChange={({ target }) =>
              onSearchChange({ ...search, report: target.value as ComparedReport })
            }
          >
            {Object.entries(reportNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </Field.Select>
        </Field.Root>
        <Field.Root>
          <Field.Label>Period</Field.Label>
          <Field.Select
            value={years}
            onChange={({ target }) =>
              onSearchChange({ report, ...(target.value === '3' ? { years: 3 as const } : {}) })
            }
          >
            <option value={1}>One year</option>
            <option value={3}>Three years</option>
          </Field.Select>
        </Field.Root>
        <Button type="submit" focusableWhenDisabled disabled={start.isPending || isRunning}>
          Run the comparison
        </Button>
      </form>
      {refused ? <Banner.Warning>{refusal(refused)}</Banner.Warning> : null}
      {kept ? (
        <p role="status">
          This was run less than half an hour ago, so it is not measured again. The next run can
          start at {shortTime(kept)}.
        </p>
      ) : null}
      {comparison && !isLost ? (
        <>
          {error ? (
            <Banner.Warning>
              {isRunning
                ? 'Couldn’t read how the run is going. Trying again.'
                : 'Couldn’t check for a newer run.'}
            </Banner.Warning>
          ) : null}
          <Figures comparison={comparison} />
        </>
      ) : error ? (
        <StoreProblem
          error={error}
          isFetching={isFetching}
          focusHeading={() => heading.current?.focus()}
          onRetry={() => void refetch()}
        >
          The last run didn&rsquo;t load. Check your connection and try again.
        </StoreProblem>
      ) : (
        <p role="status">Loading the last run…</p>
      )}
    </div>
  );
}

function refusal(error: Error) {
  const code = error instanceof ProblemError ? error.code : undefined;
  return code === 'performance.running'
    ? 'Another run is in progress. Try again in a minute.'
    : code === 'request.rate_limited'
      ? 'You just started a run. Try again in a few seconds.'
      : 'The run didn’t start. Try again.';
}

function Figures({ comparison }: { comparison: Comparison }) {
  const { state, step, steps, result } = comparison;
  const isRunning = state === 'running';
  const ways = isRunning ? comparison.measured : result?.ways;
  return (
    <section aria-labelledby="result" className="flex flex-col gap-6">
      <h2 id="result" className="sr-only">
        Result
      </h2>
      {state === 'timedOut' ? (
        <Banner.Warning>A query took longer than 60 seconds, so the run stopped.</Banner.Warning>
      ) : state === 'failed' ? (
        <Banner.Warning>The run failed. Try again.</Banner.Warning>
      ) : null}
      {/* The same element all along, so a screen reader says what changes in it. */}
      <p role="status" className={isRunning || !result ? undefined : 'text-xl font-semibold'}>
        {isRunning
          ? 'Measuring. Each way runs four times, which can take a few minutes.'
          : result
            ? outcome(result.ways)
            : 'There is no result for this comparison yet. A run can take a few minutes.'}
      </p>
      {isRunning ? (
        <progress aria-label="Steps done" value={step} max={steps} className="w-full max-w-md" />
      ) : null}
      {result && (state === 'timedOut' || state === 'failed') ? (
        <p>These figures are from the run before.</p>
      ) : null}
      {ways ? <WayTable ways={ways} /> : null}
      {result && !isRunning ? <Proof result={result} /> : null}
    </section>
  );
}

function outcome(ways: readonly WayFigures[]) {
  const orders = ways.find(({ way }) => way === 'orders');
  const summaries = ways.find(({ way }) => way === 'summaries');
  const gain = orders && summaries ? orders.medianMs / summaries.medianMs : 1;
  return gain >= fasterFrom
    ? `The summary tables are ${short.format(gain)} times faster.`
    : 'The summary tables aren’t faster here.';
}

/** Whether the ways agree, and how they were measured. */
function Proof({ result }: { result: NonNullable<Comparison['result']> }) {
  const { ways, database } = result;
  const differing = ways.filter(({ rowsThatDiffer }) => rowsThatDiffer > 0);
  return (
    <>
      {differing.length > 0 ? (
        <Banner.Danger>
          The ways don’t agree:{' '}
          {differing
            .map(
              ({ way, rowsThatDiffer }) =>
                `${whole.format(rowsThatDiffer)} rows from the ${sources[way]} differ from the orders`,
            )
            .join(', and ')}
          .
        </Banner.Danger>
      ) : (
        <p>All three ways give the same {whole.format(ways[0]?.rows ?? 0)} rows, to the cent.</p>
      )}
      <div className="text-muted-foreground flex max-w-prose flex-col gap-2 text-sm">
        <p>
          Measured {zonedDateTime(result.measuredAt)} with a warm cache on {database.server}{' '}
          {database.edition}: each way ran once to warm up and three times to measure, and the time
          is the middle one. Sales from {shortDay(result.from)} to {shortDay(result.to)}. Three
          years of orders don’t fit in the server’s memory, so reading them also waits for the disk.
        </p>
        {database.summariesBuiltAt ? (
          <p>
            The summary tables were last brought up to date{' '}
            {zonedDateTime(database.summariesBuiltAt)}.
          </p>
        ) : null}
      </div>
    </>
  );
}

const sources: Record<Way, string> = {
  orders: 'orders',
  columnstore: 'columnstore indexes',
  summaries: 'summary tables',
};

/** Two runs of the same query differ by about this much. */
const fasterFrom = 1.1;

function against(orders: WayFigures | undefined, way: WayFigures) {
  if (!orders || way === orders) {
    return '';
  }

  const gain = orders.medianMs / way.medianMs;
  return gain >= fasterFrom
    ? `${short.format(gain)} times faster`
    : gain <= 1 / fasterFrom
      ? `${short.format(1 / gain)} times slower`
      : 'About the same';
}

function WayTable({ ways }: { ways: readonly WayFigures[] }) {
  const orders = ways.find(({ way }) => way === 'orders');
  return (
    <ReportTable title="What each way took" columns={columns}>
      {(Object.keys(wayNames) as Way[]).map((name) => {
        const way = ways.find((measured) => measured.way === name);
        return (
          <ReportTable.Row key={name} name={wayNames[name]}>
            <ReportTable.Number>
              {way ? `${whole.format(Math.round(way.medianMs))} ms` : 'Waiting'}
            </ReportTable.Number>
            <ReportTable.Number>{way ? whole.format(way.pagesRead) : ''}</ReportTable.Number>
            <ReportTable.Number>{way ? whole.format(way.rowsRead) : ''}</ReportTable.Number>
            <ReportTable.Number>{way ? against(orders, way) : ''}</ReportTable.Number>
          </ReportTable.Row>
        );
      })}
    </ReportTable>
  );
}
