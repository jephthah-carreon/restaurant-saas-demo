import {
  createColumnHelper,
  tableFeatures,
  useTable,
  type ColumnDef,
  type ReactTable,
  type RowData,
} from '@tanstack/react-table';
import { createContext, use, type ReactNode } from 'react';
import { TableBox } from '../table-box/table-box';

const features = tableFeatures({});

type Features = typeof features;
type AnyTable = ReactTable<Features, never>;

/** The column helper for a table of `TData` rows: `const helper = dataTableColumns<Tenant>()`. */
export function dataTableColumns<TData extends RowData>() {
  return createColumnHelper<Features, TData>();
}

const TableContext = createContext<AnyTable | null>(null);

function useDataTable(part: string) {
  const table = use(TableContext);
  if (!table) {
    throw new Error(`DataTable.${part} must be inside DataTable.Root.`);
  }

  return table;
}

interface RootProps<TData extends RowData> {
  /** Keep the array stable between renders (state, a query's data, or a module constant). */
  data: readonly TData[];
  columns: ColumnDef<Features, TData>[];
  children: ReactNode;
}

/** A row with an id keeps its elements, and so the focus, when rows come in above it. */
function getRowId(row: RowData, index: number) {
  return typeof row === 'object' && row !== null && 'id' in row ? String(row.id) : String(index);
}

function Root<TData extends RowData>({ data, columns, children }: RootProps<TData>) {
  const table = useTable({ features, columns, data, getRowId });
  return <TableContext value={table as unknown as AnyTable}>{children}</TableContext>;
}

function Table({ caption }: { caption: string }) {
  const table = useDataTable('Table');
  const rows = table.getRowModel().rows;
  if (rows.length === 0) {
    return null;
  }

  return (
    <TableBox title={caption} className="border-border rounded-lg border">
      <table className="w-full border-collapse text-left text-sm tabular-nums">
        <caption className="sr-only">{caption}</caption>
        <thead className="bg-muted text-muted-foreground">
          {table.getHeaderGroups().map((group) => (
            <tr key={group.id}>
              {group.headers.map((header) => (
                <th key={header.id} scope="col" className="px-4 py-2.5 font-medium">
                  {header.isPlaceholder ? null : <table.FlexRender header={header} />}
                </th>
              ))}
            </tr>
          ))}
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={row.id} className="border-border border-t">
              {row.getAllCells().map((cell) => (
                <td key={cell.id} className="px-4 py-3 align-middle">
                  <table.FlexRender cell={cell} />
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </TableBox>
  );
}

function Empty({ children }: { children: ReactNode }) {
  const table = useDataTable('Empty');
  if (table.getRowModel().rows.length > 0) {
    return null;
  }

  return (
    <p className="border-border text-muted-foreground rounded-lg border border-dashed p-8 text-center">
      {children}
    </p>
  );
}

/** A read-only table: `DataTable.Root` holds the rows and columns, `Table` draws them, `Empty` shows when there are none. */
export const DataTable = { Root, Table, Empty };
