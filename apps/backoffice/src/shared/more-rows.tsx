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
  empty,
  problem,
  children,
}: {
  /** What the rows are, such as "customers". */
  what: string;
  rows: Pages;
  /** How many are loaded. */
  count: number;
  /** What to say when there are none. */
  empty: string;
  /** Shown in place of the list, when the page knows more about what went wrong. */
  problem?: ReactNode;
  /** The table, for when there are rows. */
  children: ReactNode;
}) {
  const counted = useRef<HTMLParagraphElement>(null);
  if (problem) {
    return problem;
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
      {/* The same element throughout, so a screen reader hears how the loading ended. */}
      <p ref={counted} tabIndex={-1} role="status" className="text-sm outline-none">
        {rows.isPending
          ? `Loading the ${what}…`
          : count === 0
            ? empty
            : `${rows.hasNextPage ? 'The latest ' : ''}${counts(count, what, rows.hasNextPage)}`}
      </p>
      {rows.isError && !rows.isFetchNextPageError ? (
        <Banner.Warning>
          Couldn&rsquo;t read the {what} again, so these may be out of date.
        </Banner.Warning>
      ) : null}
      {count > 0 ? children : null}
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
