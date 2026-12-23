import { StoreCard, StoreList, StorefrontPage, StorefrontTitle } from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link, Navigate } from '@tanstack/react-router';
import { LoadProblem, Loading } from '../../shared/load-problem';
import { storesQuery } from './menu-query';
import { openingText } from './opening';

/** The restaurant's stores to choose from; a restaurant with one goes straight to its menu. */
export function StoresPage() {
  const { data, error, refetch } = useQuery(storesQuery);
  if (!data) {
    return error ? (
      <LoadProblem error={error} notFound="restaurant" onRetry={() => void refetch()} />
    ) : (
      <Loading />
    );
  }

  const [first, ...others] = data.stores;
  if (first && others.length === 0) {
    return <Navigate to="/$storeSlug" params={{ storeSlug: first.slug }} replace />;
  }

  return (
    <StorefrontPage restaurant={data.restaurantName}>
      <title>{`Stores · ${data.restaurantName}`}</title>
      <StorefrontTitle title="Choose a store" />
      {first ? (
        <StoreList>
          {data.stores.map((store) => (
            <StoreCard
              key={store.slug}
              link={
                <Link to="/$storeSlug" params={{ storeSlug: store.slug }}>
                  {store.name}
                </Link>
              }
              status={openingText(store)}
            />
          ))}
        </StoreList>
      ) : (
        <p>No stores are taking orders yet.</p>
      )}
    </StorefrontPage>
  );
}
