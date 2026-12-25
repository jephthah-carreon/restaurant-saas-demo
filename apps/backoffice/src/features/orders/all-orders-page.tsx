import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { formatMoney } from '@demo/ui/money';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useMemo, useRef, useState } from 'react';
import { ProblemError } from '../../shared/api';
import { capitalized, shortDay, zonedTime } from '../../shared/dates';
import { ChosenStore, StoreProblem } from '../../shared/store-page';
import { useChanges } from '../../shared/use-changes';
import { OrderDetails } from './order-details';
import { OrderFilters } from './order-filters';
import { paymentNames, statusNames, typeNames } from './order-names';
import {
  allOrdersQuery,
  ordersKey,
  type OrderFilterValues,
  type OrderSummary,
} from './orders-query';

const helper = dataTableColumns<OrderSummary>();

/** Every order a store had, for looking one up and giving money back. The live board has the ones in hand. */
export function AllOrdersPage() {
  return (
    <ChosenStore
      heading="All orders"
      prompt="Choose the store whose orders you want to see."
      className="max-w-5xl"
    >
      {(store, focusHeading) => (
        <AllOrders key={store.id} storeId={store.id} focusHeading={focusHeading} />
      )}
    </ChosenStore>
  );
}

function AllOrders({ storeId, focusHeading }: { storeId: string; focusHeading: () => void }) {
  const queryClient = useQueryClient();
  const [filters, setFilters] = useState<OrderFilterValues>({});
  const list = useInfiniteQuery(allOrdersQuery(storeId, filters));
  const changes = useChanges<Pick<OrderSummary, 'id' | 'number'>>(ordersKey(storeId));
  const count = useRef<HTMLParagraphElement>(null);
  const orders = list.data?.pages.flatMap((page) => page.orders) ?? [];
  const { open } = changes;
  const columns = useMemo(() => columnsFor(open), [open]);

  async function loadMore() {
    const { isFetchNextPageError } = await list.fetchNextPage();
    if (!isFetchNextPageError) {
      count.current?.focus();
    }
  }

  return (
    <>
      <Link to="/orders" className="self-start text-sm underline">
        Live board
      </Link>
      <OrderFilters
        onApply={(next) => {
          setFilters(next);
          // The same search again asks again.
          void queryClient.invalidateQueries({ queryKey: allOrdersQuery(storeId, next).queryKey });
        }}
      />
      {changes.feedback}
      {list.isPending ? (
        <p role="status">Loading the orders…</p>
      ) : list.isError && (orders.length === 0 || isGone(list.error)) ? (
        <StoreProblem
          error={list.error}
          isFetching={list.isFetching}
          focusHeading={focusHeading}
          onRetry={() => {
            void list.refetch();
          }}
        />
      ) : (
        <>
          <p ref={count} tabIndex={-1} role="status" className="text-sm outline-none empty:hidden">
            {orders.length > 0 ? counted(orders.length, list.hasNextPage) : null}
          </p>
          {list.isError && !list.isFetchNextPageError ? (
            <Banner.Warning>
              Couldn&rsquo;t read the orders again, so these may be out of date.
            </Banner.Warning>
          ) : null}
          <DataTable.Root data={orders} columns={columns}>
            <DataTable.Table caption="Orders" />
            <DataTable.Empty>
              {Object.keys(filters).length > 0 ? 'No orders match.' : 'No orders yet.'}
            </DataTable.Empty>
          </DataTable.Root>
          {list.isFetchNextPageError ? (
            <Banner.Danger>More orders didn&rsquo;t load. Try again.</Banner.Danger>
          ) : null}
          {list.hasNextPage ? (
            <Button
              variant="secondary"
              className="self-start"
              disabled={list.isFetchingNextPage}
              onClick={() => void loadMore()}
            >
              {list.isFetchingNextPage ? 'Loading…' : 'Load more'}
            </Button>
          ) : null}
        </>
      )}
      {changes.dialog(
        changes.opened ? (
          <OrderDetails
            storeId={storeId}
            orderId={changes.opened.id}
            number={changes.opened.number}
            version={orders.find(({ id }) => id === changes.opened?.id)?.etag}
          />
        ) : null,
      )}
    </>
  );
}

const isGone = (error: Error) => error instanceof ProblemError && error.status === 404;

function counted(orders: number, hasMore: boolean) {
  return orders === 1
    ? hasMore
      ? 'The newest order'
      : '1 order'
    : hasMore
      ? `The newest ${orders} orders`
      : `${orders} orders`;
}

function columnsFor(open: (order: OrderSummary) => void) {
  return helper.columns([
    helper.accessor('number', {
      header: 'Order',
      cell: ({ row: { original } }) => (
        <Button
          variant="secondary"
          aria-label={`Order ${original.number}`}
          onClick={() => open(original)}
        >
          #{original.number}
        </Button>
      ),
    }),
    helper.accessor('businessDate', {
      header: 'Day',
      cell: ({ getValue }) => <span className="whitespace-nowrap">{shortDay(getValue())}</span>,
    }),
    helper.accessor('placedAt', {
      header: 'Placed',
      cell: ({ getValue }) => <span className="whitespace-nowrap">{zonedTime(getValue())}</span>,
    }),
    helper.accessor('customerName', {
      header: 'Customer',
      cell: ({ row: { original } }) =>
        original.detailsErased ? 'Erased customer' : original.customerName,
    }),
    helper.accessor('type', { header: 'Type', cell: ({ getValue }) => typeNames[getValue()] }),
    helper.accessor('status', {
      header: 'Status',
      cell: ({ getValue }) => capitalized(statusNames[getValue()]),
    }),
    helper.accessor('paymentStatus', {
      header: 'Payment',
      cell: ({ getValue }) => paymentNames[getValue()],
    }),
    helper.accessor('total', { header: 'Total', cell: ({ getValue }) => formatMoney(getValue()) }),
  ]);
}
