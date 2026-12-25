import { Banner } from '@demo/ui/banner';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import {
  CartBar,
  MenuCard,
  MenuNav,
  MenuSection,
  StorefrontPage,
  StorefrontTitle,
} from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link, useRouter } from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { LoadProblem, Loading, NoStore } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { addToCart, limitText, useCart } from '../cart/cart-store';
import { ItemDetails } from '../item/item-details';
import type { Choices } from '../item/selection';
import { TableNotice } from '../table/table-notice';
import { useTable } from '../table/table-store';
import {
  menuQuery,
  storesQuery,
  tagNames,
  typesOffered,
  type MenuItem,
  type StorefrontMenu,
} from './menu-query';
import { openingText } from './opening';

/** What one store sells, by category. `itemId` is the dish whose details are open. */
export function MenuPage({
  storeSlug,
  itemId,
}: {
  storeSlug: string;
  itemId?: string | undefined;
}) {
  const { data, errorUpdateCount, isFetching, refetch } = useQuery(menuQuery(storeSlug));
  if (data === undefined) {
    return errorUpdateCount > 0 ? (
      <LoadProblem retrying={isFetching} onRetry={() => void refetch()} />
    ) : (
      <Loading />
    );
  }

  return data === null ? <NoStore /> : <StoreMenu menu={data} openedId={itemId} />;
}

function StoreMenu({ menu, openedId }: { menu: StorefrontMenu; openedId: string | undefined }) {
  const { restaurantName, store, categories, items, pricesIncludeTax, surcharge } = menu;
  const { data: stores } = useQuery(storesQuery);
  const router = useRouter();
  const cart = useCart(store.slug);
  const inCart = cart.reduce((count, { quantity }) => count + quantity, 0);
  const table = useTable(store.slug);
  const takesOrders = typesOffered(menu, table).length > 0;
  const [added, setAdded] = useState('');
  const { hash } = router.history.location;

  useEffect(() => {
    // The router looked for the category before the menu was there.
    document.getElementById(hash.slice(1))?.scrollIntoView();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- only the address the menu opened with
  }, []);

  const itemsById = new Map(items.map((item) => [item.id, item]));

  const opened = openedId === undefined ? undefined : itemsById.get(openedId);

  const isClosing = useRef(false);

  function close() {
    if (isClosing.current) {
      return;
    }

    isClosing.current = true;
    if (router.history.location.state.openedFromMenu) {
      router.history.back();
    } else {
      void router.navigate({
        to: '/$storeSlug',
        params: { storeSlug: store.slug },
        replace: true,
        resetScroll: false,
      });
    }
  }

  function add(choices: Choices, price: MenuItem['price']) {
    if (!opened) {
      return null;
    }

    const { id: menuItemId, name } = opened;
    const limit = addToCart(store.slug, { menuItemId, name, ...choices, price });
    if (limit) {
      return limitText[limit];
    }

    setAdded(`${name} is in your cart. Items in it: ${inCart + 1}.`);
    close();
    return null;
  }

  const isGone = openedId !== undefined && opened === undefined;
  useEffect(() => {
    isClosing.current = false;
    if (isGone) {
      close();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- close only reads the address at the moment it runs
  }, [openedId, isGone]);

  return (
    <StorefrontPage
      restaurant={restaurantName}
      aside={stores && stores.stores.length > 1 ? <Link to="/">Change store</Link> : null}
    >
      <title>{`Menu · ${store.name}`}</title>
      <StorefrontTitle title={store.name} titleRef={focusAfterMove}>
        {store.isOpen ? <p>{openingText(store)}</p> : null}
        <p>{pricesIncludeTax ? 'Prices include GST.' : 'Prices are before tax.'}</p>
      </StorefrontTitle>
      <p aria-live="polite" className="sr-only">
        {added}
      </p>
      {table ? <TableNotice table={table} menu={menu} /> : null}
      {surcharge ? (
        <Banner.Info>
          {`${surcharge.name}: ${surcharge.percent}% is added to orders today.`}
        </Banner.Info>
      ) : null}
      {store.isOpen ? null : <Banner.Warning>{openingText(store)}</Banner.Warning>}
      {categories.length === 0 ? (
        <p>There&rsquo;s nothing on this menu yet.</p>
      ) : (
        <>
          <MenuNav sections={categories} />
          {categories.map(({ id, name, itemIds }) => (
            <MenuSection key={id} id={id} name={name}>
              {itemIds.map((itemId) => {
                const item = itemsById.get(itemId);
                return item ? (
                  <MenuCard
                    key={itemId}
                    name={
                      <Link
                        to="/$storeSlug"
                        params={{ storeSlug: store.slug }}
                        search={{ item: itemId }}
                        resetScroll={false}
                        state={{ openedFromMenu: true }}
                      >
                        {item.name}
                      </Link>
                    }
                    description={item.description}
                    price={formatMoney(item.price)}
                    tags={item.dietaryTags.map((tag) => tagNames[tag])}
                    imageUrl={item.image?.small.url}
                    soldOut={item.isSoldOut}
                  />
                ) : null;
              })}
            </MenuSection>
          ))}
        </>
      )}
      {takesOrders && inCart > 0 ? (
        <CartBar>
          <Link to="/$storeSlug/cart" params={{ storeSlug: store.slug }}>
            {`View cart, ${inCart} ${inCart === 1 ? 'item' : 'items'}`}
          </Link>
        </CartBar>
      ) : null}
      <Dialog.Root
        open={opened !== undefined}
        onOpenChange={(open) => {
          if (!open) {
            close();
          }
        }}
      >
        <Dialog.Popup>
          {opened ? (
            <ItemDetails
              key={opened.id}
              item={opened}
              pricesIncludeTax={pricesIncludeTax}
              action={takesOrders ? { label: 'Add to cart', run: add } : undefined}
            />
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </StorefrontPage>
  );
}
