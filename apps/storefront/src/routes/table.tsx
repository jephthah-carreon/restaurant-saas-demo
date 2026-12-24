import { createFileRoute } from '@tanstack/react-router';
import { NoTable, TablePage } from '../features/table/table-page';
import { useHashToken } from '../shared/use-hash-token';

/** The token stands after the #, so the browser never sends it with an address. */
export const Route = createFileRoute('/table')({ component: TableRoute });

function TableRoute() {
  const token = useHashToken('/table', 't');
  return token ? <TablePage key={token} token={token} /> : <NoTable />;
}
