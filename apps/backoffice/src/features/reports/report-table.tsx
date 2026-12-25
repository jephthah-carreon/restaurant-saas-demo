import type { ReactNode } from 'react';

/** A titled table of figures: a name in front and numbers to its right, close enough together for a phone. */
export function ReportTable({
  title,
  columns,
  total,
  children,
}: {
  title: string;
  /** The first is the names; the others are numbers. */
  columns: readonly string[];
  /** The row that adds the others up. */
  total?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section aria-label={title} className="flex min-w-0 flex-col gap-3">
      <h3 className="font-semibold">{title}</h3>
      {/* It takes focus so the keyboard can scroll it, which not every browser does by itself. */}
      <div
        role="group"
        aria-label={`${title}, table`}
        // eslint-disable-next-line jsx-a11y-x/no-noninteractive-tabindex
        tabIndex={0}
        className="border-border focus-visible:outline-ring overflow-x-auto rounded-lg border focus-visible:outline-2 print:overflow-visible print:border-0"
      >
        <table className="w-full border-collapse text-sm tabular-nums print:text-[0.65rem]">
          <caption className="sr-only">{title}</caption>
          <thead className="bg-muted text-muted-foreground">
            <tr>
              {columns.map((column, index) => (
                <th
                  key={column}
                  scope="col"
                  className={`px-3 py-2 print:px-1.5 print:py-1 font-medium ${index === 0 ? 'text-left' : 'text-right'}`}
                >
                  {column}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>{children}</tbody>
          {total ? (
            // Printed once, at the end, and not at the foot of every page.
            <tfoot className="bg-muted font-semibold print:table-row-group">{total}</tfoot>
          ) : null}
        </table>
      </div>
    </section>
  );
}

function Row({ name, children }: { name: string; children: ReactNode }) {
  return (
    <tr className="border-border break-inside-avoid border-t">
      <th
        scope="row"
        className="min-w-28 print:min-w-20 px-3 py-2 print:px-1.5 print:py-1 text-left [font-weight:inherit] wrap-break-word"
      >
        {name}
      </th>
      {children}
    </tr>
  );
}

function NumberCell({ children }: { children: ReactNode }) {
  return (
    <td className="px-3 py-2 print:px-1.5 print:py-1 text-right whitespace-nowrap">{children}</td>
  );
}

ReportTable.Row = Row;
ReportTable.Number = NumberCell;
