import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { formatMoney } from '@demo/ui/money';
import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useMemo, type ReactNode } from 'react';
import { ProblemError } from '../../shared/api';
import { capitalized, shortDate, shortDay } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { useChanges } from '../../shared/use-changes';
import { OrderDetails } from '../orders/order-details';
import { paymentNames, statusNames, typeNames } from '../orders/order-names';
import { customerName } from './customers-page';
import {
  customerOrdersQuery,
  customerQuery,
  type Customer,
  type CustomerOrder,
} from './customers-query';
import { EraseCustomer } from './erase-customer';
import { MoreRows } from './more-rows';

const helper = dataTableColumns<CustomerOrder>();

/** One customer, with their orders in the stores the member works in. */
export function CustomerPage({ customerId }: { customerId: string }) {
  const { data, error, refetch } = useQuery(customerQuery(customerId));

  return (
    <div className="flex max-w-5xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">{data ? customerName(data) : 'Customer'}</h1>
      {data ? (
        <>
          <Details customer={data} />
          <EraseCustomer customer={data} />
          <Orders customerId={customerId} />
        </>
      ) : error instanceof ProblemError && error.status === 404 ? (
        <p>There is no customer here.</p>
      ) : error ? (
        <>
          <Banner.Danger>This customer didn&rsquo;t load. Check your connection.</Banner.Danger>
          <Button className="self-start" onClick={() => void refetch()}>
            Try again
          </Button>
        </>
      ) : (
        <p role="status">Loading…</p>
      )}
    </div>
  );
}

function Details({ customer }: { customer: Customer }) {
  return (
    <>
      {customer.isErased ? <p>The details of this customer were erased.</p> : null}
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
        {customer.email ? <Fact name="Email">{customer.email}</Fact> : null}
        {customer.phone ? <Fact name="Phone">{customer.phone}</Fact> : null}
        {customer.isErased ? null : (
          <Fact name="Marketing">{customer.marketingConsent ? 'Agreed' : 'Not agreed'}</Fact>
        )}
        <Fact name="Paid orders">{customer.orderCount}</Fact>
        {customer.firstOrderAt ? (
          <Fact name="First order">{shortDate(customer.firstOrderAt)}</Fact>
        ) : null}
        {customer.lastOrderAt ? (
          <Fact name="Last order">{shortDate(customer.lastOrderAt)}</Fact>
        ) : null}
      </dl>
    </>
  );
}

function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-muted-foreground">{name}</dt>
      <dd className="min-w-0 wrap-break-word">{children}</dd>
    </>
  );
}

function Orders({ customerId }: { customerId: string }) {
  const queryClient = useQueryClient();
  const canOpen = useSession().me.permissions.includes('orders.read');
  const list = useInfiniteQuery(customerOrdersQuery(customerId));
  const { queryKey } = customerOrdersQuery(customerId);
  const changes = useChanges<Pick<CustomerOrder, 'id' | 'number' | 'storeId'>>(queryKey);
  const orders = list.data?.pages.flatMap((page) => page.orders) ?? [];
  const isOpen = changes.opened !== null;
  const { open } = changes;
  const columns = useMemo(() => columnsFor(canOpen ? open : undefined), [canOpen, open]);

  // An order can be cancelled or refunded while it is open.
  useEffect(
    () =>
      isOpen
        ? () =>
            void queryClient.invalidateQueries({
              queryKey: customerOrdersQuery(customerId).queryKey,
            })
        : undefined,
    [isOpen, customerId, queryClient],
  );

  return (
    <section aria-label="Orders" className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">Orders</h2>
      {changes.feedback}
      <MoreRows what="orders" rows={list} count={orders.length}>
        <DataTable.Root data={orders} columns={columns}>
          <DataTable.Table caption="Orders" />
          <DataTable.Empty>No orders in your stores.</DataTable.Empty>
        </DataTable.Root>
      </MoreRows>
      {changes.dialog(
        changes.opened ? (
          <OrderDetails
            storeId={changes.opened.storeId}
            orderId={changes.opened.id}
            number={changes.opened.number}
            version={undefined}
          />
        ) : null,
      )}
    </section>
  );
}

function columnsFor(open?: (order: CustomerOrder) => void) {
  return helper.columns([
    helper.accessor('number', {
      header: 'Order',
      cell: ({ row: { original } }) =>
        open ? (
          <Button
            variant="secondary"
            aria-label={`Order ${original.number} at ${original.storeName}`}
            onClick={() => open(original)}
          >
            #{original.number}
          </Button>
        ) : (
          `#${original.number}`
        ),
    }),
    helper.accessor('businessDate', {
      header: 'Day',
      cell: ({ getValue }) => <span className="whitespace-nowrap">{shortDay(getValue())}</span>,
    }),
    helper.accessor('storeName', { header: 'Store' }),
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
