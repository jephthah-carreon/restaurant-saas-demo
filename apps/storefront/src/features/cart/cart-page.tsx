import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import {
  CartBar,
  CartLineCard,
  CartList,
  CartTotals,
  StorefrontPage,
  StorefrontTitle,
} from '@demo/ui/storefront';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { LoadProblem, Loading, NoStore } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { useSettled } from '../../shared/use-settled';
import { ItemDetails } from '../item/item-details';
import { firstType, menuQuery, typesOffered, type StorefrontMenu } from '../menu/menu-query';
import { openingText } from '../menu/opening';
import { TableNotice } from '../table/table-notice';
import { useTable, type Table } from '../table/table-store';
import {
  changeLine,
  limitText,
  maxQuantity,
  removeLine,
  setQuantity,
  useCart,
  type CartLine,
} from './cart-store';
import { quoteQuery, type Quote, type QuoteLine } from './quote-query';

/** What the customer wants from one store, at the prices the server answers with. */
export function CartPage({ storeSlug }: { storeSlug: string }) {
  const { data, errorUpdateCount, isFetching, refetch } = useQuery(menuQuery(storeSlug));
  if (data === undefined) {
    return errorUpdateCount > 0 ? (
      <LoadProblem retrying={isFetching} onRetry={() => void refetch()} />
    ) : (
      <Loading />
    );
  }

  return data === null ? <NoStore /> : <StoreCart menu={data} />;
}

function StoreCart({ menu }: { menu: StorefrontMenu }) {
  const { restaurantName, store, items, pricesIncludeTax } = menu;
  const lines = useCart(store.slug);
  const settled = useSettled(lines);
  const table = useTable(store.slug);
  const orderType = firstType(menu, table);
  const { data, errorUpdateCount, isError, isFetching, isPlaceholderData, isStale, refetch } =
    useQuery(quoteQuery(store.slug, orderType, settled));
  const isUpdating = settled !== lines || isPlaceholderData || (isStale && isFetching);
  const [announced, setAnnounced] = useState('');
  const [changingKey, setChangingKey] = useState<string>();
  const title = useRef<HTMLHeadingElement>(null);
  const changeButton = useRef<Element>(null);

  const itemsById = new Map(items.map((item) => [item.id, item]));
  const changing = lines.find(({ key }) => key === changingKey);
  const changingItem = changing && itemsById.get(changing.menuItemId);

  if (changingKey !== undefined && !changingItem) {
    // The dish left the menu: its choices don't open again by themselves when it returns.
    setChangingKey(undefined);
  }

  const queryClient = useQueryClient();
  const hasProblem = data?.quote.lines.some(({ problem }) => problem !== null) ?? false;
  useEffect(() => {
    if (hasProblem) {
      // The menu on this page is older than the quote, and still offers what sold out.
      void queryClient.invalidateQueries(menuQuery(store.slug));
    }
  }, [hasProblem, queryClient, store.slug]);

  function remove({ key, name }: CartLine) {
    removeLine(store.slug, key);
    setAnnounced(`${name} was removed. Dishes left: ${lines.length - 1}.`);
    if (lines.length === 1) {
      title.current?.focus();
    }
  }

  return (
    <StorefrontPage
      restaurant={restaurantName}
      aside={
        <Link to="/$storeSlug" params={{ storeSlug: store.slug }}>
          Back to the menu
        </Link>
      }
    >
      <title>{`Cart · ${store.name}`}</title>
      <StorefrontTitle
        title="Your cart"
        titleRef={(element) => {
          title.current = element;
          focusAfterMove(element);
        }}
      >
        <p>{store.name}</p>
      </StorefrontTitle>
      <p aria-live="polite" className="sr-only">
        {announced}
      </p>
      {table ? <TableNotice table={table} menu={menu} /> : null}
      {lines.length === 0 ? (
        <p>Your cart is empty.</p>
      ) : (
        <>
          <StoreNotice menu={menu} table={table} />
          <CartList>
            {lines.map((line) => {
              const { key, name, quantity } = line;
              const priced = data?.byKey.get(key);
              const isCurrent = priced?.quantity === quantity;
              return (
                <CartLineCard
                  key={key}
                  name={name}
                  details={priced ? detailsOf(priced) : []}
                  unitPrice={priced && !priced.problem ? formatMoney(priced.unitPrice) : null}
                  total={priced && !priced.problem && isCurrent ? formatMoney(priced.total) : null}
                  notes={priced ? notesOf(line, priced) : []}
                  quantity={quantity}
                  maxQuantity={maxQuantity}
                  onQuantity={(value) => setQuantity(store.slug, key, value)}
                  onChange={
                    itemsById.get(line.menuItemId)?.modifierGroups.length
                      ? () => {
                          changeButton.current = document.activeElement;
                          setChangingKey(key);
                        }
                      : undefined
                  }
                  onRemove={() => remove(line)}
                />
              );
            })}
          </CartList>
          {isError || (!data && errorUpdateCount > 0) ? (
            <Banner.Danger>
              <p>
                {data
                  ? 'These prices may be out of date.'
                  : 'The prices didn’t load. Your cart is kept.'}
              </p>
              <Button
                variant="secondary"
                disabled={isFetching}
                focusableWhenDisabled
                onClick={() => void refetch()}
              >
                Try again
              </Button>
            </Banner.Danger>
          ) : data ? null : (
            <p>Getting prices…</p>
          )}
          {data ? (
            <Totals quote={data.quote} isUpdating={isUpdating} isAtTable={table !== null} />
          ) : null}
          {data?.quote.canBePlaced ? (
            <CartBar>
              <Link to="/$storeSlug/checkout" params={{ storeSlug: store.slug }}>
                Go to checkout
              </Link>
            </CartBar>
          ) : null}
        </>
      )}
      <Dialog.Root
        open={changingItem !== undefined}
        onOpenChange={(open) => {
          if (!open) {
            setChangingKey(undefined);
          }
        }}
      >
        <Dialog.Popup
          finalFocus={() =>
            changeButton.current instanceof HTMLElement && changeButton.current.isConnected
              ? changeButton.current
              : title.current
          }
        >
          {changing && changingItem ? (
            <ItemDetails
              key={changing.key}
              item={changingItem}
              pricesIncludeTax={pricesIncludeTax}
              choices={changing}
              action={{
                label: 'Save choices',
                run: (choices, price) => {
                  const { id: menuItemId, name } = changingItem;
                  const line = { menuItemId, name, ...choices, price };
                  const limit = changeLine(store.slug, changing.key, line);
                  if (limit) {
                    return limitText[limit];
                  }

                  setChangingKey(undefined);
                  setAnnounced(`The choices of ${name} are saved.`);
                  return null;
                },
              }}
            />
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </StorefrontPage>
  );
}

/** Why nothing can be ordered from the store now. */
function StoreNotice({ menu, table }: { menu: StorefrontMenu; table: Table | null }) {
  const { store } = menu;
  if (typesOffered(menu, table).length === 0) {
    // At a table, its own notice says so.
    return table ? null : (
      <Banner.Warning>This store isn&rsquo;t taking online orders right now.</Banner.Warning>
    );
  }

  return store.isOpen ? null : (
    <Banner.Warning>
      {`${openingText(store)}. You can order when the store opens. Your cart is kept until then.`}
    </Banner.Warning>
  );
}

function Totals({
  quote,
  isUpdating,
  isAtTable,
}: {
  quote: Quote;
  isUpdating: boolean;
  isAtTable: boolean;
}) {
  const { lines, subtotal, deliveryFee, surcharge, taxes, total, problems, pricesIncludeTax } =
    quote;
  if (lines.every(({ problem }) => problem !== null)) {
    return null;
  }

  return (
    <>
      {problems.includes('cartTooLarge') ? (
        <Banner.Warning>
          This is more than one online order can have. Remove something to order.
        </Banner.Warning>
      ) : null}
      <CartTotals
        isUpdating={isUpdating}
        rows={[
          { label: 'Items', amount: formatMoney(subtotal) },
          ...(deliveryFee ? [{ label: 'Delivery fee', amount: formatMoney(deliveryFee) }] : []),
          ...(surcharge ? [{ label: surcharge.name, amount: formatMoney(surcharge.amount) }] : []),
          ...taxes.map(({ name, amount }) => ({
            label: pricesIncludeTax ? `Includes ${name}` : name,
            amount: formatMoney(amount),
          })),
        ]}
        total={formatMoney(total)}
        note={
          deliveryFee || isAtTable
            ? 'Any tip is added at checkout.'
            : 'Any delivery fee and tip are added at checkout.'
        }
      />
    </>
  );
}

/** The choices, and under them each part of a combo with its own. */
const detailsOf = ({ options, parts }: QuoteLine) =>
  [options, ...parts.map((part) => [part, ...part.options])]
    .map((names) => names.map(({ name }) => name).join(', '))
    .filter((text) => text !== '');

const fixChoices = 'Change your choices or remove it to order the rest.';

/** What the customer should know about a line: why it can't be ordered, or that its price changed. */
function notesOf({ price }: CartLine, { problem, options, parts, unitPrice }: QuoteLine) {
  switch (problem) {
    case 'soldOut':
      return ['Sold out. Remove it to order the rest.'];
    case 'notOnMenu':
      return ['No longer on the menu. Remove it to order the rest.'];
    case 'choiceSoldOut':
      return [
        ...new Set(
          [...options, ...parts.flatMap((part) => [part, ...part.options])]
            .filter(({ isSoldOut }) => isSoldOut)
            .map(({ name }) => `${name} is sold out. ${fixChoices}`),
        ),
      ];
    case 'choiceNotOffered':
      return [`A choice is no longer offered. ${fixChoices}`];
    case 'wrongChoices':
      return [
        `${parts.find((part) => part.problem !== null)?.name ?? 'This dish'} needs other choices. Change them or remove it to order the rest.`,
      ];
    case null:
      return price.amount === unitPrice.amount
        ? []
        : [`The price was ${formatMoney(price)} and is now ${formatMoney(unitPrice)}.`];
  }
}
