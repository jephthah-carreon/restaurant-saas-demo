import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import {
  useQuery,
  useQueryClient,
  type QueryKey,
  type UseQueryOptions,
} from '@tanstack/react-query';
import { useRef, type ReactNode } from 'react';
import { flushSync } from 'react-dom';
import { ProblemError } from './api';
import { sessionKey, type Me } from './session';
import { useSession } from './session-provider';

type Store = Me['stores']['open'][number];

/**
 * A page about the store picked in the store switcher, which asks for one when none is. It reads `query` itself, since a
 * route's loader doesn't know the store, and keeps a failed read inside the page, except one the role doesn't allow. What was
 * read stays when reading it again fails, unless the store is no longer theirs. Each store's content starts afresh.
 */
export function StorePage<T, TKey extends QueryKey>({
  query,
  children,
  ...page
}: {
  heading: string;
  prompt: string;
  query: (storeId: string) => UseQueryOptions<T, Error, T, TKey>;
  /** How wide it may get. */
  className?: string;
  children: (data: T) => ReactNode;
}) {
  return (
    <ChosenStore {...page}>
      {(store, focusHeading) => (
        <StoreData key={store.id} query={query(store.id)} focusHeading={focusHeading}>
          {children}
        </StoreData>
      )}
    </ChosenStore>
  );
}

/** The heading of a page about the store picked in the store switcher, and what `children` make of that store. */
export function ChosenStore({
  heading,
  prompt,
  className = 'max-w-3xl',
  children,
}: {
  heading: string;
  prompt: string;
  /** How wide it may get. */
  className?: string;
  children: (store: Store, focusHeading: () => void) => ReactNode;
}) {
  const { me, storeId, chooseStore } = useSession();
  const title = useRef<HTMLHeadingElement>(null);
  const stores = me.stores.open;
  const store = stores.find(({ id }) => id === storeId);

  return (
    <div className={`flex flex-col gap-6 ${className}`}>
      <h1 ref={title} tabIndex={-1} className="text-2xl font-semibold outline-none">
        {heading} at {store ? store.name : 'a store'}
      </h1>
      {store ? (
        <Chosen store={store} focusHeading={() => title.current?.focus()}>
          {children}
        </Chosen>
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

function Chosen({
  store,
  focusHeading,
  children,
}: {
  store: Store;
  focusHeading: () => void;
  children: (store: Store, focusHeading: () => void) => ReactNode;
}) {
  return children(store, focusHeading);
}

function StoreData<T, TKey extends QueryKey>({
  query,
  focusHeading,
  children,
}: {
  query: UseQueryOptions<T, Error, T, TKey>;
  focusHeading: () => void;
  children: (data: T) => ReactNode;
}) {
  const { data, error, isError, isFetching, refetch } = useQuery(query);
  const lost = error instanceof ProblemError && (error.status === 403 || error.status === 404);
  if (data !== undefined && !lost) {
    return children(data);
  }

  if (!isError) {
    return <p role="status">Loading…</p>;
  }

  return (
    <StoreProblem
      error={error}
      isFetching={isFetching}
      focusHeading={focusHeading}
      onRetry={() => void refetch()}
    />
  );
}

/** Why nothing about the store shows, and the way on. A refusal of the role is thrown, for the page that explains it. */
export function StoreProblem({
  error,
  isFetching,
  focusHeading,
  onRetry,
  children = <>This store didn&rsquo;t load. Check your connection and try again.</>,
}: {
  error: Error;
  isFetching: boolean;
  /** Takes the focus from a button that goes away. */
  focusHeading: () => void;
  onRetry: () => void;
  /** What didn’t load, on a page about something else. */
  children?: ReactNode;
}) {
  const queryClient = useQueryClient();
  if (error instanceof ProblemError && error.status === 403) {
    // An earlier visit's refusal is asked about again before it counts, since throwing it stops the read.
    if (isFetching) {
      return <p role="status">Loading…</p>;
    }

    throw error;
  }

  if (error instanceof ProblemError && error.status === 404) {
    return (
      <>
        <Banner.Danger>This store is no longer one of yours.</Banner.Danger>
        <Button
          className="self-start"
          onClick={() => {
            focusHeading();
            void queryClient.invalidateQueries({ queryKey: sessionKey });
          }}
        >
          Show my stores
        </Button>
      </>
    );
  }

  return (
    <>
      <Banner.Danger>{children}</Banner.Danger>
      <Button
        className="self-start"
        onClick={() => {
          focusHeading();
          onRetry();
        }}
      >
        Try again
      </Button>
    </>
  );
}
