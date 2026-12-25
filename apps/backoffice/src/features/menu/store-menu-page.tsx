import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import type { ReactNode } from 'react';
import { backoffice } from '../../shared/api';
import { zonedDateTime } from '../../shared/dates';
import { listed } from '../../shared/listed';
import { StorePage } from '../../shared/store-page';
import { SoldOutForm } from './sold-out-form';
import { StorePriceForm } from './store-price-form';
import {
  groupsOf,
  itemEntry,
  optionEntry,
  storeMenuQuery,
  type StoreMenu,
  type StoreMenuEntry,
} from './store-menu-query';
import { useMenuChanges } from './use-menu-changes';

/** The shared menu as the store picked in the store switcher sells it. */
export function StoreMenuPage() {
  return (
    <StorePage
      heading="Menu"
      prompt="Prices, hiding and stock are set store by store. Choose a store."
      query={storeMenuQuery}
    >
      {(menu) => <StoreMenuEditor menu={menu} />}
    </StorePage>
  );
}

type Opened = { kind: 'price' | 'soldOut'; entry: StoreMenuEntry };

function StoreMenuEditor({ menu }: { menu: StoreMenu }) {
  const { storeId } = menu;
  const { opened, open, announce, done, change, busy, feedback, dialog } = useMenuChanges<Opened>();

  async function backInStock({ kind, id, name }: StoreMenuEntry) {
    const result = await change(
      () =>
        kind === 'item'
          ? backoffice.DELETE('/api/backoffice/stores/{storeId}/menu/items/{menuItemId}/sold-out', {
              params: { path: { storeId, menuItemId: id } },
            })
          : backoffice.DELETE(
              '/api/backoffice/stores/{storeId}/menu/options/{modifierOptionId}/sold-out',
              { params: { path: { storeId, modifierOptionId: id } } },
            ),
      `Couldn't put ${name} back in stock. Try again.`,
    );
    if (result) {
      announce(`${name} is back in stock.`);
    }
  }

  function actions(entry: StoreMenuEntry) {
    return menu.canChange ? (
      <>
        <Button
          variant="secondary"
          aria-label={`Edit ${entry.name}`}
          disabled={busy}
          onClick={() => open({ kind: 'price', entry })}
        >
          Edit
        </Button>
        {entry.soldOut ? (
          <Button
            variant="secondary"
            aria-label={`Put ${entry.name} back in stock`}
            focusableWhenDisabled
            disabled={busy}
            onClick={() => void backInStock(entry)}
          >
            Back in stock
          </Button>
        ) : (
          <Button
            variant="secondary"
            aria-label={`Mark ${entry.name} sold out`}
            disabled={busy}
            onClick={() => open({ kind: 'soldOut', entry })}
          >
            Sold out
          </Button>
        )}
      </>
    ) : null;
  }

  return (
    <>
      <p className="text-muted-foreground">
        What this store changes about the shared menu. Other stores keep theirs.
      </p>
      {menu.readOnlyReason ? <Banner.Info>{menu.readOnlyReason}</Banner.Info> : null}
      {feedback}
      {menu.items.length === 0 ? <p>The menu has no items yet.</p> : null}
      {menu.items.length > 0 ? (
        <Entries id="items" name="Items">
          {menu.items
            .map((item) => itemEntry(item, menu))
            .map((entry) => (
              <EntryRow key={entry.id} entry={entry}>
                {actions(entry)}
              </EntryRow>
            ))}
        </Entries>
      ) : null}
      {groupsOf(menu.options).map(({ id, name, options }) => (
        <Entries key={id} id={id} name={name}>
          {options
            .map((option) => optionEntry(option, menu.items))
            .map((entry) => (
              <EntryRow key={entry.id} entry={entry}>
                {actions(entry)}
              </EntryRow>
            ))}
        </Entries>
      ))}
      {dialog(
        opened?.kind === 'price' ? (
          <StorePriceForm
            menu={menu}
            entry={opened.entry}
            onSaved={() => done(`${opened.entry.name} saved.`)}
          />
        ) : opened?.kind === 'soldOut' ? (
          <SoldOutForm
            storeId={storeId}
            entry={opened.entry}
            onSaved={() => done(`${opened.entry.name} marked sold out.`)}
          />
        ) : null,
      )}
    </>
  );
}

function Entries({ id, name, children }: { id: string; name: string; children: ReactNode }) {
  const headingId = `store-menu-${id}`;
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-3">
      <h2 id={headingId} className="text-xl font-semibold">
        {name}
      </h2>
      <ul className="border-border divide-border flex flex-col divide-y rounded-md border">
        {children}
      </ul>
    </section>
  );
}

function EntryRow({ entry, children }: { entry: StoreMenuEntry; children: ReactNode }) {
  const { name, base, own, isHidden, soldOut, standsFor, lacking } = entry;
  return (
    <li className="flex flex-wrap items-center gap-3 p-3">
      <div className="min-w-48 flex-1">
        <h3 className="font-medium">{name}</h3>
        <p className="flex flex-wrap gap-x-3 tabular-nums">
          {own ? <span className="font-medium">{formatMoney(own)} here</span> : null}
          <span className="text-muted-foreground">Base price {formatMoney(base)}</span>
        </p>
        {standsFor ? <p className="text-sm">{`Stands for ${standsFor}`}</p> : null}
        {lacking.length > 0 ? (
          <p className="text-sm">
            {`Sold out to customers: too little left to choose from in ${listed(lacking)}`}
          </p>
        ) : null}
        {isHidden ? <p className="text-sm">Hidden here</p> : null}
        {soldOut ? (
          <p className="text-sm">
            {`Sold out${soldOut.until ? ` until ${zonedDateTime(soldOut.until)}` : ''}, marked by ${soldOut.setBy ?? 'platform support'}`}
          </p>
        ) : null}
      </div>
      <div className="flex flex-wrap gap-2">{children}</div>
    </li>
  );
}
