import type { ReactNode } from 'react';

/** A titled table of figures: a name in front and numbers to its right, close enough together for a phone. */
export function ReportTable({
  title,
  columns,
  children,
}: {
  title: string;
  /** The first is the names; the others are numbers. */
  columns: readonly string[];
  children: ReactNode;
}) {
  return (
    <section aria-label={title} className="flex min-w-0 flex-col gap-3">
      <h3 className="font-semibold">{title}</h3>
      <div className="border-border overflow-x-auto rounded-lg border">
        <table className="w-full border-collapse text-sm tabular-nums">
          <caption className="sr-only">{title}</caption>
          <thead className="bg-muted text-muted-foreground">
            <tr>
              {columns.map((column, index) => (
                <th
                  key={column}
                  scope="col"
                  className={`px-3 py-2 font-medium ${index === 0 ? 'text-left' : 'text-right'}`}
                >
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>{children}</tbody>
        </table>
      </div>
    </section>
  );
}

function Row({ name, children }: { name: string; children: ReactNode }) {
  return (
    <tr className="border-border border-t">
      <th scope="row" className="px-3 py-2 text-left font-normal wrap-anywhere">
        {name}
      </th>
      {children}
    </tr>
  );
}

function NumberCell({ children }: { children: ReactNode }) {
  return <td className="px-3 py-2 text-right">{children}</td>;
}

ReportTable.Row = Row;
ReportTable.Number = NumberCell;
