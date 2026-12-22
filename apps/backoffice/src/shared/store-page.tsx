import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQuery, type QueryKey, type UseQueryOptions } from '@tanstack/react-query';
import { useRef, type ReactNode } from 'react';
import { flushSync } from 'react-dom';
import { useSession } from './session-provider';

/**
 * A page about the store picked in the store switcher, which asks for one when none is. It reads `query` itself, since a
 * route's loader doesn't know the store, and keeps a failed read inside the page. Each store's content starts afresh.
 */
export function StorePage<T, TKey extends QueryKey>({
  heading,
  prompt,
  query,
  children,
}: {
  heading: string;
  prompt: string;
  query: (storeId: string) => UseQueryOptions<T, Error, T, TKey>;
  children: (data: T) => ReactNode;
}) {
  const { me, storeId, chooseStore } = useSession();
  const title = useRef<HTMLHeadingElement>(null);
  const stores = me.stores.open;
  const store = stores.find(({ id }) => id === storeId);

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <h1 ref={title} tabIndex={-1} className="text-2xl font-semibold outline-none">
        {heading} at {store ? store.name : 'a store'}
      </h1>
      {store ? (
        <StoreData key={store.id} query={query(store.id)} onRetry={() => title.current?.focus()}>
          {children}
        </StoreData>
      ) : (
        <>
          <p>{stores.length > 0 ? prompt : 'You have no stores yet.'}</p>
          <div className="flex flex-wrap gap-3">
            {stores.map(({ id, name }) => (
              <Button
                key={id}
                variant="secondary"
                onClick={() => {
                  // The heading names the store before it takes the focus this button is about to lose.
                  flushSync(() => chooseStore(id));
                  title.current?.focus();
                }}
              >
                {name}
              </Button>
            ))}
          </div>
        </>
      )}
    </div>
  );
}

function StoreData<T, TKey extends QueryKey>({
  query,
  onRetry,
  children,
}: {
  query: UseQueryOptions<T, Error, T, TKey>;
  onRetry: () => void;
  children: (data: T) => ReactNode;
}) {
  const { data, isError, refetch } = useQuery(query);
  if (data !== undefined) {
    return children(data);
  }

  if (!isError) {
    return <p role="status">Loading…</p>;
  }

  return (
    <>
      <Banner.Danger>
        This store didn&rsquo;t load. Check your connection and try again.
      </Banner.Danger>
      <Button
        className="self-start"
        onClick={() => {
          onRetry();
          void refetch();
        }}
      >
        Try again
      </Button>
    </>
  );
}
