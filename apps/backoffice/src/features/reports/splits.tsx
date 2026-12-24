import { formatMoney, type Money } from '@demo/ui/money';
import { typeNames } from '../orders/order-names';
import { ReportTable } from './report-table';
import type { CurrencySales } from './reports-query';

const sourceNames: Record<CurrencySales['bySource'][number]['source'], string> = {
  web: 'Website',
  pos: 'Till',
  kiosk: 'Kiosk',
  app: 'App',
  marketplace: 'Delivery app',
};

interface Part {
  id: string;
  name: string;
  netSales: Money;
  orders: number;
}

/** The same net sales three times: by where they came from, how they were ordered, and which store made them. */
export function Splits({ sales }: { sales: CurrencySales }) {
  return (
    <div className="grid gap-6 lg:grid-cols-2">
      <Split
        title="Sales by source"
        parts={sales.bySource.map((row) => ({
          id: row.source,
          name: sourceNames[row.source],
          ...row,
        }))}
      />
      <Split
        title="Sales by order type"
        parts={sales.byType.map((row) => ({ id: row.type, name: typeNames[row.type], ...row }))}
      />
      {sales.byStore.length > 1 ? (
        <Split
          title="Sales by store"
          parts={sales.byStore.map((row) => ({ id: row.storeId, ...row }))}
        />
      ) : null}
    </div>
  );
}

const percent = new Intl.NumberFormat(undefined, { style: 'percent', maximumFractionDigits: 0 });

function Split({ title, parts }: { title: string; parts: Part[] }) {
  const total = parts.reduce((sum, { netSales }) => sum + netSales.amount, 0);
  // With more given back than sold somewhere, the parts aren't shares of the whole.
  const hasShares = total > 0 && parts.every(({ netSales }) => netSales.amount >= 0);

  return (
    <ReportTable title={title} columns={['Name', 'Net sales', 'Orders', 'Share']}>
      {parts.map(({ id, name, netSales, orders }) => {
        const share = hasShares ? netSales.amount / total : null;
        return (
          <ReportTable.Row key={id} name={name}>
            <ReportTable.Number>{formatMoney(netSales)}</ReportTable.Number>
            <ReportTable.Number>{orders}</ReportTable.Number>
            <ReportTable.Number>
              {share === null ? '–' : percent.format(share)}
              {share === null ? null : (
                <span className="bg-muted mt-1 block h-1.5 w-full min-w-10 rounded-full">
                  <span
                    className="bg-chart block h-full rounded-full"
                    style={{ width: `${share * 100}%` }}
                  />
                </span>
              )}
            </ReportTable.Number>
          </ReportTable.Row>
        );
      })}
    </ReportTable>
  );
}
