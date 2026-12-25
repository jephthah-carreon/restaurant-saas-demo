import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { DataTable, dataTableColumns } from './data-table';

interface Tenant {
  name: string;
  stores: number;
}

const helper = dataTableColumns<Tenant>();
const columns = helper.columns([
  helper.accessor('name', { header: 'Restaurant' }),
  helper.accessor('stores', { header: 'Stores' }),
]);

test('the table has a caption, a header row and one row per item', () => {
  render(
    <DataTable.Root
      data={[
        { name: 'Harbor Grill', stores: 2 },
        { name: 'Sunrise', stores: 1 },
      ]}
      columns={columns}
    >
      <DataTable.Table caption="Tenants" />
      <DataTable.Empty>No tenants yet.</DataTable.Empty>
    </DataTable.Root>,
  );

  const table = screen.getByRole('table', { name: 'Tenants' });
  const [header, ...rows] = within(table).getAllByRole('row');
  expect(
    within(header!)
      .getAllByRole('columnheader')
      .map((cell) => cell.textContent),
  ).toEqual(['Restaurant', 'Stores']);
  expect(
    rows.map((row) =>
      within(row)
        .getAllByRole('cell')
        .map((cell) => cell.textContent),
    ),
  ).toEqual([
    ['Harbor Grill', '2'],
    ['Sunrise', '1'],
  ]);
  expect(screen.queryByText('No tenants yet.')).not.toBeInTheDocument();
});

test('with no items only the empty message shows', () => {
  render(
    <DataTable.Root data={[]} columns={columns}>
      <DataTable.Table caption="Tenants" />
      <DataTable.Empty>No tenants yet.</DataTable.Empty>
    </DataTable.Root>,
  );

  expect(screen.queryByRole('table')).not.toBeInTheDocument();
  expect(screen.getByText('No tenants yet.')).toBeVisible();
});

test('the keyboard reaches a table that is wider than the page', async () => {
  render(
    <DataTable.Root data={[{ name: 'Harbor Grill', stores: 2 }]} columns={columns}>
      <DataTable.Table caption="Restaurants" />
    </DataTable.Root>,
  );

  await userEvent.tab();

  expect(screen.getByRole('group', { name: 'Restaurants, table' })).toHaveFocus();
});

test('the focus stays with its row when a new row comes in above it', () => {
  const orders = dataTableColumns<{ id: string }>();
  const buttons = orders.columns([
    orders.accessor('id', {
      header: 'Order',
      cell: ({ getValue }) => <button type="button">{getValue()}</button>,
    }),
  ]);
  const tableOf = (...ids: string[]) => (
    <DataTable.Root data={ids.map((id) => ({ id }))} columns={buttons}>
      <DataTable.Table caption="Orders" />
    </DataTable.Root>
  );
  const { rerender } = render(tableOf('15'));
  screen.getByRole('button', { name: '15' }).focus();

  rerender(tableOf('16', '15'));

  expect(screen.getByRole('button', { name: '15' })).toHaveFocus();
});
