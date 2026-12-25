import { Button } from '@demo/ui/button';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { Field } from '@demo/ui/field';
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useRef, useState } from 'react';
import { shortDate } from '../../shared/dates';
import { customersQuery, searchKey, type Customer } from './customers-query';
import { MoreRows } from './more-rows';

const helper = dataTableColumns<Customer>();

const columns = helper.columns([
  helper.accessor('name', {
    header: 'Customer',
    cell: ({ row: { original } }) => (
      <Link
        to="/customers/$customerId"
        params={{ customerId: original.id }}
        className="font-medium underline"
      >
        {customerName(original)}
      </Link>
    ),
  }),
  helper.accessor('email', { header: 'Email' }),
  helper.accessor('phone', {
    header: 'Phone',
    cell: ({ getValue }) => <span className="whitespace-nowrap">{getValue()}</span>,
  }),
  helper.accessor('orderCount', { header: 'Paid orders' }),
  helper.accessor('firstOrderAt', {
    header: 'First order',
    cell: ({ getValue }) => <Day at={getValue()} />,
  }),
  helper.accessor('lastOrderAt', {
    header: 'Last order',
    cell: ({ getValue }) => <Day at={getValue()} />,
  }),
]);

/** Everyone who ordered from the restaurant, in any of its stores. */
export function CustomersPage() {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState(() => queryClient.getQueryData<string>(searchKey) ?? '');
  const field = useRef<HTMLInputElement>(null);
  const list = useInfiniteQuery(customersQuery(search));
  const customers = list.data?.pages.flatMap((page) => page.customers) ?? [];

  function find(next: string) {
    setSearch(next);
    queryClient.setQueryData(searchKey, next);
    // The same search again asks again.
    void queryClient.invalidateQueries({ queryKey: customersQuery(next).queryKey });
  }

  return (
    <div className="flex max-w-5xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Customers</h1>
      <form
        role="search"
        onSubmit={(event) => {
          event.preventDefault();
          find(field.current!.value.trim());
        }}
        className="flex flex-wrap items-start gap-4"
      >
        <Field.Root>
          <Field.Label>Name, email address or phone number</Field.Label>
          <Field.Control
            ref={field}
            type="search"
            maxLength={254}
            autoComplete="off"
            defaultValue={search}
          />
          <Field.Hint>A part of it is enough. For a phone number, at least 4 digits.</Field.Hint>
        </Field.Root>
        <div className="flex gap-3 sm:pt-[1.625rem]">
          <Button type="submit">Search</Button>
          {search ? (
            <Button
              variant="ghost"
              onClick={() => {
                field.current!.value = '';
                field.current!.focus();
                find('');
              }}
            >
              Show all customers
            </Button>
          ) : null}
        </div>
      </form>
      <MoreRows what="customers" rows={list} count={customers.length}>
        <DataTable.Root data={customers} columns={columns}>
          <DataTable.Table caption="Customers" />
          <DataTable.Empty>
            {search ? 'No customers match.' : 'Nobody has ordered yet.'}
          </DataTable.Empty>
        </DataTable.Root>
      </MoreRows>
    </div>
  );
}

function Day({ at }: { at: unknown }) {
  return at ? <span className="whitespace-nowrap">{shortDate(at)}</span> : 'Never paid';
}

/** What a customer is called when there may be no name left. */
export function customerName({ name, isErased }: Pick<Customer, 'name' | 'isErased'>) {
  return isErased ? 'Erased customer' : (name ?? 'No name given');
}
