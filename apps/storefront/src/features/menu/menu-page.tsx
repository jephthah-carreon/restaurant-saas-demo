import { Banner } from '@demo/ui/banner';
import { formatMoney } from '@demo/ui/money';
import {
  MenuCard,
  MenuNav,
  MenuSection,
  StorefrontPage,
  StorefrontTitle,
} from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { RefusedError } from '../../shared/api';
import { LoadProblem, Loading } from '../../shared/load-problem';
import { menuQuery, storesQuery, tagNames, type StorefrontMenu } from './menu-query';
import { openingText } from './opening';

/** What one store sells, by category. */
export function MenuPage({ storeSlug }: { storeSlug: string }) {
  const { data, error, refetch } = useQuery(menuQuery(storeSlug));
  // A refused menu replaces the one shown: the store may have closed for good.
  if (!data || (error instanceof RefusedError && error.status === 404)) {
    return error ? (
      <LoadProblem error={error} notFound="store" onRetry={() => void refetch()} />
    ) : (
      <Loading />
    );
  }

  return <StoreMenu menu={data} />;
}

function StoreMenu({ menu }: { menu: StorefrontMenu }) {
  const { restaurantName, store, categories, items } = menu;
  const { data: stores } = useQuery(storesQuery);
  const itemsById = new Map(items.map((item) => [item.id, item]));

  return (
    <StorefrontPage
      restaurant={restaurantName}
      aside={stores && stores.stores.length > 1 ? <Link to="/">Change store</Link> : null}
    >
      <title>{`Menu · ${store.name}`}</title>
      <StorefrontTitle title={store.name}>
        {store.isOpen ? <p>{openingText(store)}</p> : null}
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
                    name={item.name}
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
    </StorefrontPage>
  );
}
