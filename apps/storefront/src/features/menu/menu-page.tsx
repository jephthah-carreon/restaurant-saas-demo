import { Banner } from '@demo/ui/banner';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import {
  MenuCard,
  MenuNav,
  MenuSection,
  StorefrontPage,
  StorefrontTitle,
} from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link, useRouter } from '@tanstack/react-router';
import { useEffect, useRef } from 'react';
import { LoadProblem, Loading, NoStore } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { ItemDetails } from '../item/item-details';
import { menuQuery, storesQuery, tagNames, type StorefrontMenu } from './menu-query';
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
  const { restaurantName, store, categories, items, pricesIncludeTax } = menu;
  const { data: stores } = useQuery(storesQuery);
  const router = useRouter();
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
            <ItemDetails key={opened.id} item={opened} pricesIncludeTax={pricesIncludeTax} />
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </StorefrontPage>
  );
}
