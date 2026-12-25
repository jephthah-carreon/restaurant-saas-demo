import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { formatMoney } from '@demo/ui/money';
import { useQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { ComboField } from './combo-field';
import type { PeriodSearch } from './period';
import { ReportTable } from './report-table';
import {
  topProductsQuery,
  type ComboCounting,
  type ProductOrder,
  type TopProducts as Products,
} from './reports-query';

/** What sold the most, by money or by number. */
export function TopProducts({ storeId, period }: { storeId: string | null; period: PeriodSearch }) {
  const [by, setBy] = useState<ProductOrder>('netSales');
  const [combos, setCombos] = useState<ComboCounting>('parts');
  const order = useRef<HTMLSelectElement>(null);
  const { data, isError, isPlaceholderData, refetch } = useQuery(
    topProductsQuery(storeId, period, by, combos),
  );
  const shown = isError && isPlaceholderData ? undefined : data;

  if (shown?.products.length === 0 && !isPlaceholderData) {
    return null;
  }

  return (
    <div aria-busy={isPlaceholderData} className="flex max-w-2xl flex-col gap-4">
      {shown ? <Tables products={shown.products} /> : null}
      {isError ? (
        <>
          {shown ? (
            <Banner.Warning>
              Couldn&rsquo;t read the top products again, so these may be out of date.
            </Banner.Warning>
          ) : (
            <Banner.Danger>The top products didn&rsquo;t load.</Banner.Danger>
          )}
          <Button
            className="self-start"
            onClick={() => {
              // The button goes away.
              order.current?.focus();
              void refetch();
            }}
          >
            Try again
          </Button>
        </>
      ) : null}
      <p role="status" className="text-sm empty:hidden">
        {!isError && (!data || isPlaceholderData) ? 'Loading the top products…' : null}
      </p>
      <div className="flex flex-wrap gap-4 print:hidden">
        <Field.Root>
          <Field.Label>Order by</Field.Label>
          <Field.Select
            ref={order}
            value={by}
            onChange={(event) => setBy(event.target.value as ProductOrder)}
          >
            <option value="netSales">Net sales</option>
            <option value="quantity">Number sold, less returned</option>
          </Field.Select>
        </Field.Root>
        <ComboField value={combos} onChange={setCombos} />
      </div>
    </div>
  );
}

function Tables({ products }: { products: Products['products'] }) {
  const currencies = [...new Set(products.map(({ netSales }) => netSales.currency))];
  return currencies.map((currency) => (
    <ReportTable
      key={currency}
      title={currencies.length === 1 ? 'Top products' : `Top products in ${currency}`}
      columns={['Product', 'Sold, less returned', 'Net sales']}
    >
      {products
        .filter(({ netSales }) => netSales.currency === currency)
        .map(({ menuItemId, name, quantity, netSales }) => (
          <ReportTable.Row key={menuItemId} name={name}>
            <ReportTable.Number>{quantity}</ReportTable.Number>
            <ReportTable.Number>{formatMoney(netSales)}</ReportTable.Number>
          </ReportTable.Row>
        ))}
    </ReportTable>
  ));
}
