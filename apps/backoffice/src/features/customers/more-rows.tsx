import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useRef, type ReactNode } from 'react';

/** The parts of an infinite query a list needs. */
interface Pages {
  isPending: boolean;
  isError: boolean;
  isFetchingNextPage: boolean;
  isFetchNextPageError: boolean;
  hasNextPage: boolean;
  refetch: () => unknown;
  fetchNextPage: () => Promise<{ isFetchNextPageError: boolean }>;
}

/** A list that comes a page at a time: how many there are, the table, and the button for more. */
export function MoreRows({
  what,
  rows,
  count,
  children,
}: {
  /** What the rows are, such as "customers". */
  what: string;
  rows: Pages;
  /** How many are loaded. */
  count: number;
  children: ReactNode;
}) {
  const counted = useRef<HTMLParagraphElement>(null);
  if (rows.isPending) {
    return <p role="status">Loading the {what}…</p>;
  }

  if (rows.isError && count === 0) {
    return (
      <>
        <Banner.Danger>The {what} didn&rsquo;t load. Check your connection.</Banner.Danger>
        <Button className="self-start" onClick={() => void rows.refetch()}>
          Try again
        </Button>
      </>
    );
  }

  async function loadMore() {
    const { isFetchNextPageError } = await rows.fetchNextPage();
    if (!isFetchNextPageError) {
      counted.current?.focus();
    }
  }

  return (
    <>
      <p ref={counted} tabIndex={-1} role="status" className="text-sm outline-none empty:hidden">
        {count === 0
          ? null
          : `${rows.hasNextPage ? 'The latest ' : ''}${counts(count, what, rows.hasNextPage)}`}
      </p>
      {rows.isError && !rows.isFetchNextPageError ? (
        <Banner.Warning>
          Couldn&rsquo;t read the {what} again, so these may be out of date.
        </Banner.Warning>
      ) : null}
      {children}
      {rows.isFetchNextPageError ? (
        <Banner.Danger>More {what} didn&rsquo;t load. Try again.</Banner.Danger>
      ) : null}
      {rows.hasNextPage ? (
        <Button
          variant="secondary"
          className="self-start"
          disabled={rows.isFetchingNextPage}
          onClick={() => void loadMore()}
        >
          {rows.isFetchingNextPage ? 'Loading…' : 'Load more'}
        </Button>
      ) : null}
    </>
  );
}

function counts(count: number, what: string, hasMore: boolean) {
  const one = what.slice(0, -1);
  return count === 1 ? (hasMore ? one : `1 ${one}`) : `${count} ${what}`;
}
