import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { formatMoney, formatMoneyShort } from '@demo/ui/money';
import { Component, lazy, Suspense, type ReactNode } from 'react';
import { clockHour, dayOfMonth, monthOnly, shortDay, shortMonth } from '../../shared/dates';
import type { Dashboard, TrendPoint } from './reports-query';

// The chart library is large, and most pages of the back office have no chart.
const ColumnChart = lazy(() => import('@demo/ui/lib/charts/column-chart'));

type Step = Dashboard['trendStep'];

const names: Record<Step, string> = {
  hour: 'Net sales by hour',
  day: 'Net sales by day',
  month: 'Net sales by month',
};

/** The whole name of a step, such as "Dec 24, 2026". */
export function stepName({ start, hour }: TrendPoint, step: Step) {
  return hour !== null ? clockHour(hour) : step === 'month' ? shortMonth(start) : shortDay(start);
}

/** As short as it gets, for under a chart. */
function tickName({ start, hour }: TrendPoint, step: Step) {
  return hour !== null ? clockHour(hour) : step === 'month' ? monthOnly(start) : dayOfMonth(start);
}

const helper = dataTableColumns<TrendPoint & { name: string }>();

const columns = helper.columns([
  helper.accessor('name', {
    header: 'When',
    cell: ({ row: { original } }) => (
      <span className="whitespace-nowrap">
        {original.name}
        {original.isPartial ? ' (a part of it)' : ''}
      </span>
    ),
  }),
  helper.accessor('netSales', {
    header: 'Net sales',
    cell: ({ getValue }) => formatMoney(getValue()),
  }),
  helper.accessor('orders', { header: 'Orders' }),
]);

/** Net sales over the period, as a chart and as a table with the same numbers. */
export function SalesTrend({
  points,
  step,
  currency,
}: {
  points: TrendPoint[];
  step: Step;
  currency: string;
}) {
  const rows = points.map((point) => ({ ...point, name: stepName(point, step) }));
  return (
    <section aria-label={names[step]} className="flex flex-col gap-3">
      <h3 className="font-semibold">{names[step]}</h3>
      <div className="h-64">
        <ChartBoundary>
          <Suspense fallback={null}>
            <ColumnChart
              label={names[step]}
              columns={rows.map((row) => ({
                id: `${row.start} ${row.hour}`,
                tick: tickName(row, step),
                value: row.netSales.amount,
                isPartial: row.isPartial,
                readout: <Readout row={row} />,
              }))}
              formatValue={(amount) => formatMoneyShort({ amount, currency })}
            />
          </Suspense>
        </ChartBoundary>
      </div>
      {points.some(({ isPartial }) => isPartial) ? (
        <p className="text-muted-foreground text-sm">
          A lighter bar has only a part of its {step}.
        </p>
      ) : null}
      <details>
        <summary className="cursor-pointer text-sm underline">
          Show these numbers as a table
        </summary>
        <div className="pt-3">
          <DataTable.Root data={rows} columns={columns}>
            <DataTable.Table caption={names[step]} />
          </DataTable.Root>
        </div>
      </details>
    </section>
  );
}

/** The chart is a file of its own, which can fail to load. The table has the same numbers. */
class ChartBoundary extends Component<{ children: ReactNode }, { hasFailed: boolean }> {
  override state = { hasFailed: false };

  static getDerivedStateFromError() {
    return { hasFailed: true };
  }

  override render() {
    return this.state.hasFailed ? (
      <p className="text-muted-foreground text-sm">
        The chart didn&rsquo;t load. Reload the page to try again, or open the table below.
      </p>
    ) : (
      this.props.children
    );
  }
}

function Readout({ row }: { row: TrendPoint & { name: string } }) {
  return (
    <>
      <p className="font-semibold">{formatMoney(row.netSales)}</p>
      <p>{row.orders === 1 ? '1 order' : `${row.orders} orders`}</p>
      <p className="text-muted-foreground">
        {row.name}
        {row.isPartial ? ', a part of it' : ''}
      </p>
    </>
  );
}
