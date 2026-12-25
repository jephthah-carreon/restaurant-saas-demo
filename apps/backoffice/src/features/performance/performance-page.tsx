import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useId, useRef } from 'react';
import { ProblemError } from '../../shared/api';
import { shortDay, zonedDateTime } from '../../shared/dates';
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
  const query = comparisonQuery(report, years);
  const { data: comparison, error, isFetching, refetch } = useQuery(query);
  const queryClient = useQueryClient();
  const start = useMutation({
    mutationFn: () => startComparison(report, years),
    onSuccess: (started) => queryClient.setQueryData(query.queryKey, started),
    networkMode: 'always',
  });
  const isRunning = comparison?.state === 'running';
  const change = (next: ComparisonSearch) => {
    start.reset();
    onSearchChange(next);
  };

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
      </div>
      <form
        className="flex flex-wrap items-end gap-4"
        onSubmit={(event) => {
          event.preventDefault();
          start.mutate();
        }}
      >
        <Field.Root>
          <Field.Label>Report</Field.Label>
          <Field.Select
            value={report}
            onChange={({ target }) => change({ ...search, report: target.value as ComparedReport })}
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
              change({ report, ...(target.value === '3' ? { years: 3 as const } : {}) })
            }
          >
            <option value={1}>One year</option>
            <option value={3}>Three years</option>
          </Field.Select>
        </Field.Root>
        <Button type="submit" disabled={start.isPending || isRunning}>
          Run the comparison
        </Button>
      </form>
      {start.error ? <Banner.Warning>{refusal(start.error)}</Banner.Warning> : null}
      {comparison ? (
        <Figures comparison={comparison} />
      ) : error ? (
        <StoreProblem
          error={error}
          isFetching={isFetching}
          focusHeading={() => heading.current?.focus()}
          onRetry={() => void refetch()}
        />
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
  const { state, result } = comparison;
  if (state === 'running') {
    return (
      <>
        <Progress step={comparison.step} steps={comparison.steps} />
        <WayTable ways={comparison.measured} />
      </>
    );
  }

  return (
    <>
      {state === 'timedOut' ? (
        <Banner.Warning>A query took longer than 60 seconds, so the run stopped.</Banner.Warning>
      ) : state === 'failed' ? (
        <Banner.Warning>The run failed. Try again.</Banner.Warning>
      ) : null}
      {result ? <Result result={result} /> : null}
      {state === 'none' ? (
        <p>Nobody has run this comparison yet. It takes up to a few minutes.</p>
      ) : null}
    </>
  );
}

function Progress({ step, steps }: { step: number; steps: number }) {
  const label = useId();
  return (
    <div className="flex flex-col gap-2">
      <p role="status">Measuring. Each way runs four times, which can take a few minutes.</p>
      <p id={label} className="sr-only">
        Steps done
      </p>
      <progress aria-labelledby={label} value={step} max={steps} className="w-full max-w-md" />
    </div>
  );
}

function Result({ result }: { result: NonNullable<Comparison['result']> }) {
  const { ways, database } = result;
  const orders = ways.find(({ way }) => way === 'orders');
  const summaries = ways.find(({ way }) => way === 'summaries');
  const differing = ways.filter(({ rowsThatDiffer }) => rowsThatDiffer > 0);
  const gain = orders && summaries ? orders.medianMs / summaries.medianMs : 1;
  return (
    <div className="flex flex-col gap-6">
      <p role="status" className="text-xl font-semibold">
        {gain >= fasterFrom
          ? `The summary tables are ${short.format(gain)} times faster.`
          : 'The summary tables aren’t faster here.'}
      </p>
      <WayTable ways={ways} />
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
        <p>All three ways give the same {whole.format(orders?.rows ?? 0)} rows, to the cent.</p>
      )}
      <div className="text-muted-foreground flex max-w-prose flex-col gap-2 text-sm">
        <p>
          Measured {zonedDateTime(result.measuredAt)} with a warm cache on {database.server}{' '}
          {database.edition}: each way ran once to warm up and three times to measure, and the time
          is the middle one. Sales from {shortDay(result.from)} to {shortDay(result.to)}.
        </p>
        {database.summariesBuiltAt ? (
          <p>
            The summary tables were last brought up to date{' '}
            {zonedDateTime(database.summariesBuiltAt)}.
          </p>
        ) : null}
      </div>
    </div>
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
