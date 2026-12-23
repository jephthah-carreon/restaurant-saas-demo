import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { QRCodeSVG } from 'qrcode.react';
import { useState, type ReactNode } from 'react';
import { flushSync } from 'react-dom';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { StorePage } from '../../shared/store-page';
import { useChanges } from '../../shared/use-changes';
import { AddTable, RenameTable } from './table-forms';
import { tablesQuery, type StoreTable, type StoreTables } from './tables-query';

/** The tables of the store picked in the store switcher, each with the QR code to print and put on it. */
export function TablesPage() {
  return (
    <StorePage
      heading="Tables"
      prompt="Tables are set store by store. Choose a store."
      query={tablesQuery}
      className="max-w-5xl"
    >
      {(tables) => <TableList list={tables} />}
    </StorePage>
  );
}

function TableList({ list }: { list: StoreTables }) {
  const { storeId, storeName, tables, canChange, readOnlyReason } = list;
  const { opened, open, announce, done, change, busy, feedback, dialog } = useChanges<StoreTable>(
    tablesQuery(storeId).queryKey,
  );
  const [printing, setPrinting] = useState<string | null>(null);
  const target = ({ id, etag }: StoreTable) => ({
    params: { path: { storeId, tableId: id }, header: { 'If-Match': etag } },
  });

  function printOnly(id: string) {
    window.addEventListener('afterprint', () => setPrinting(null), { once: true });
    // The other tables must be gone before the browser takes the page to print.
    flushSync(() => setPrinting(id));
    window.print();
  }

  async function replaceCode(table: StoreTable) {
    const result = await change(
      () =>
        backoffice.POST(
          '/api/backoffice/stores/{storeId}/tables/{tableId}/replace-code',
          target(table),
        ),
      "Couldn't replace the code. Try again.",
    );
    if (result) {
      announce(`Table ${table.name} has a new code. Print it and put it on the table.`);
    }
  }

  async function archive(table: StoreTable) {
    const result = await change(
      () => backoffice.DELETE('/api/backoffice/stores/{storeId}/tables/{tableId}', target(table)),
      "Couldn't archive the table. Try again.",
    );
    if (result) {
      announce(`Table ${table.name} archived.`);
    }
  }

  return (
    <>
      <div className="flex flex-col gap-6 print:hidden">
        <p>Customers scan a table&rsquo;s code to order and pay from their seat.</p>
        {readOnlyReason ? <Banner.Info>{readOnlyReason}</Banner.Info> : null}
        {feedback}
        {tables.length > 0 ? (
          <Button className="self-start" onClick={() => window.print()}>
            Print all codes
          </Button>
        ) : (
          <p>This store has no tables yet.{canChange ? ' Add the first one below.' : ''}</p>
        )}
      </div>
      {tables.length > 0 ? (
        <ul className="grid grid-cols-[repeat(auto-fill,minmax(15rem,1fr))] gap-4">
          {tables.map((table) => (
            <TableCard
              key={table.id}
              table={table}
              storeName={storeName}
              leftOut={printing !== null && printing !== table.id}
            >
              <Button
                variant="secondary"
                aria-label={`Print table ${table.name}`}
                onClick={() => printOnly(table.id)}
              >
                Print
              </Button>
              {canChange ? (
                <>
                  <Button
                    variant="secondary"
                    aria-label={`Rename table ${table.name}`}
                    disabled={busy}
                    onClick={() => open(table)}
                  >
                    Rename
                  </Button>
                  <ConfirmButton
                    aria-label={`Replace code of table ${table.name}`}
                    title={`Replace the code of table ${table.name}?`}
                    description="The printed code stops working at once. Print the new one and put it on the table."
                    disabled={busy}
                    onConfirm={() => void replaceCode(table)}
                  >
                    Replace code
                  </ConfirmButton>
                  <ConfirmButton
                    aria-label={`Archive table ${table.name}`}
                    title={`Archive table ${table.name}?`}
                    description="Its printed code stops working at once, and it can't be brought back. Past orders keep the table's name."
                    disabled={busy}
                    onConfirm={() => void archive(table)}
                  >
                    Archive
                  </ConfirmButton>
                </>
              ) : null}
            </TableCard>
          ))}
        </ul>
      ) : null}
      {canChange ? (
        <AddTable storeId={storeId} onAdded={({ name }) => done(`Table ${name} added.`)} />
      ) : null}
      {dialog(
        opened ? (
          <RenameTable
            storeId={storeId}
            table={opened}
            onSaved={({ name }) => done(`Table ${name} saved.`)}
          />
        ) : null,
      )}
    </>
  );
}

/** What goes on the table when printed; its buttons stay on the screen. */
function TableCard({
  table: { id, name, link },
  storeName,
  leftOut,
  children,
}: {
  table: StoreTable;
  storeName: string;
  /** Another table is being printed alone. */
  leftOut: boolean;
  children: ReactNode;
}) {
  const headingId = `table-${id}`;
  return (
    <li
      aria-labelledby={headingId}
      className={`border-border flex break-inside-avoid flex-col items-center gap-3 rounded-md border p-4 text-center ${leftOut ? 'print:hidden' : ''}`}
    >
      <h2 id={headingId} className="text-xl font-semibold break-words">
        Table {name}
      </h2>
      <QRCodeSVG
        value={link}
        size={176}
        marginSize={4}
        role="img"
        aria-label={`QR code for table ${name}`}
      />
      <p>Scan to order and pay</p>
      <p className="text-muted-foreground text-sm">{storeName}</p>
      <div className="flex flex-wrap justify-center gap-2 print:hidden">{children}</div>
    </li>
  );
}
