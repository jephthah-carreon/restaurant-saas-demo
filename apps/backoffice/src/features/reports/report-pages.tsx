import { formatMoney, type Money } from '@demo/ui/money';
import type { ReactNode } from 'react';
import { dayName } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { reasonNames } from '../orders/order-names';
import { ComboField } from './combo-field';
import type { PeriodSearch } from './period';
import { rate } from './rate';
import { ReportFrame } from './report-frame';
import { ReportTable } from './report-table';
import {
  dayReportQuery,
  productReportQuery,
  refundReportQuery,
  taxReportQuery,
  type ComboCounting,
  type ProductAmounts,
  type SalesFigures,
} from './reports-query';

interface PageProps {
  period: PeriodSearch;
  onPeriodChange: (period: PeriodSearch) => void;
}

/** A table's name, with its currency when there are several. */
const titleIn = (title: string, currency: string, currencies: readonly unknown[]) =>
  currencies.length === 1 ? title : `${title} in ${currency}`;

export function DayReportPage(props: PageProps) {
  const { storeId } = useSession();
  return (
    <ReportFrame title="Sales by day" query={dayReportQuery(storeId, props.period)} {...props}>
      {({ currencies }) =>
        currencies.map(({ currency, total, days }) => (
          <ReportTable
            key={currency}
            title={titleIn('Sales by day', currency, currencies)}
            columns={[
              'Day',
              'Orders',
              'Gross sales',
              'Discounts',
              'Refunds',
              'Net sales',
              'Tax',
              'Tips',
              'Fees',
              'Total collected',
            ]}
            total={<Row name="Total" values={figureValues(total)} />}
          >
            {days.length === 0 ? (
              <tr className="border-border border-t">
                <td colSpan={10} className="px-3 py-2">
                  None of these days has started yet.
                </td>
              </tr>
            ) : null}
            {days.map(({ day, figures }) => (
              <Row key={day} name={dayName(day)} values={figureValues(figures)} />
            ))}
          </ReportTable>
        ))
      }
    </ReportFrame>
  );
}

const figureValues = (figures: SalesFigures) => [
  figures.orders,
  figures.grossSales,
  figures.discounts,
  figures.refunds,
  figures.netSales,
  figures.tax,
  figures.tips,
  figures.fees,
  figures.collected,
];

export function ProductReportPage({
  combos,
  onCombosChange,
  ...props
}: PageProps & { combos: ComboCounting; onCombosChange: (combos: ComboCounting) => void }) {
  const { storeId } = useSession();
  return (
    <ReportFrame
      title="Sales by product"
      query={productReportQuery(storeId, props.period, combos)}
      choices={
        <>
          <div className="self-start print:hidden">
            <ComboField value={combos} onChange={onCombosChange} />
          </div>
          <p className="hidden print:block">
            Combos are counted as {combos === 'whole' ? 'one product' : 'the items in them'}.
          </p>
        </>
      }
      {...props}
    >
      {({ currencies }) =>
        currencies.length === 0 ? (
          <Nothing>Nothing was sold in this period.</Nothing>
        ) : (
          currencies.map(({ currency, total, products }) => (
            <ReportTable
              key={currency}
              title={titleIn('Sales by product', currency, currencies)}
              columns={[
                'Product',
                'Sold',
                'Returned',
                'Gross sales',
                'Discounts',
                'Refunds',
                'Net sales',
              ]}
              total={<Row name="Total" values={productValues(total)} />}
            >
              {products.map(({ menuItemId, name, amounts }) => (
                <Row key={menuItemId} name={name} values={productValues(amounts)} />
              ))}
            </ReportTable>
          ))
        )
      }
    </ReportFrame>
  );
}

const productValues = (amounts: ProductAmounts) => [
  amounts.sold,
  amounts.returned,
  amounts.grossSales,
  amounts.discounts,
  amounts.refunds,
  amounts.netSales,
];

export function TaxReportPage(props: PageProps) {
  const { storeId } = useSession();
  return (
    <ReportFrame title="Taxes" query={taxReportQuery(storeId, props.period)} {...props}>
      {({ currencies }) =>
        currencies.length === 0 ? (
          <Nothing>No tax was charged in this period.</Nothing>
        ) : (
          currencies.map(({ currency, taxes, collected, refunded, left }) => (
            <ReportTable
              key={currency}
              title={titleIn('Taxes', currency, currencies)}
              columns={['Tax', 'Taxable sales', 'Collected', 'Given back', 'Left']}
              // Several taxes can be on the same sale, so adding those sales up would count them twice.
              total={<Row name="Total" values={[null, collected, refunded, left]} />}
            >
              {taxes.map((tax) => (
                <Row
                  key={`${tax.code} ${tax.name} ${tax.rate}`}
                  name={`${tax.name} ${rate.format(tax.rate)}`}
                  values={[tax.taxableSales, tax.collected, tax.refunded, tax.left]}
                />
              ))}
            </ReportTable>
          ))
        )
      }
    </ReportFrame>
  );
}

export function RefundReportPage(props: PageProps) {
  const { storeId } = useSession();
  return (
    <ReportFrame
      title="Refunds and discounts"
      query={refundReportQuery(storeId, props.period)}
      {...props}
    >
      {({ currencies }) =>
        currencies.map(({ currency, refunds, refunded, discounts, discounted }) => {
          const sum = (part: 'items' | 'fees' | 'tax' | 'tips'): Money => ({
            amount: refunds.reduce((all, row) => all + row[part].amount, 0),
            currency,
          });
          return (
            <div key={currency} className="flex flex-col gap-6">
              {refunds.length === 0 ? (
                <Nothing>No money went back in this period.</Nothing>
              ) : (
                <ReportTable
                  title={titleIn('Refunds by reason', currency, currencies)}
                  columns={['Reason', 'Times', 'Items', 'Fees', 'Tax', 'Tips', 'Total']}
                  total={
                    <Row
                      name="Total"
                      values={[
                        timesOf(refunds),
                        sum('items'),
                        sum('fees'),
                        sum('tax'),
                        sum('tips'),
                        refunded,
                      ]}
                    />
                  }
                >
                  {refunds.map((row) => (
                    <Row
                      key={row.reason}
                      name={reasonNames[row.reason]}
                      values={[row.count, row.items, row.fees, row.tax, row.tips, row.total]}
                    />
                  ))}
                </ReportTable>
              )}
              {discounts.length === 0 ? (
                <Nothing>No discounts were given in this period.</Nothing>
              ) : (
                <ReportTable
                  title={titleIn('Discounts', currency, currencies)}
                  columns={['Discount', 'Times', 'Amount']}
                  total={<Row name="Total" values={[timesOf(discounts), discounted]} />}
                >
                  {discounts.map(({ kind, code, count: times, amount }) => (
                    <Row
                      key={`${kind} ${code}`}
                      name={code === null ? 'Given by staff' : `Code ${code}`}
                      values={[times, amount]}
                    />
                  ))}
                </ReportTable>
              )}
            </div>
          );
        })
      }
    </ReportFrame>
  );
}

const timesOf = (rows: readonly { count: number }[]) =>
  rows.reduce((all, row) => all + row.count, 0);

const count = new Intl.NumberFormat();

function Row({ name, values }: { name: string; values: readonly (Money | number | null)[] }) {
  return (
    <ReportTable.Row name={name}>
      {values.map((value, index) => (
        <ReportTable.Number key={index}>
          {value === null
            ? '–'
            : typeof value === 'number'
              ? count.format(value)
              : formatMoney(value)}
        </ReportTable.Number>
      ))}
    </ReportTable.Row>
  );
}

function Nothing({ children }: { children: ReactNode }) {
  return (
    <p className="border-border text-muted-foreground rounded-lg border border-dashed p-8 text-center">
      {children}
    </p>
  );
}
