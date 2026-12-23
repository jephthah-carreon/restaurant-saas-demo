import { Button } from '@demo/ui/button';
import { StorefrontMessage } from '@demo/ui/storefront';
import { Link } from '@tanstack/react-router';
import { focusAfterMove } from './title-focus';

export function Loading() {
  return (
    <StorefrontMessage title="Loading…">
      <title>Loading…</title>
    </StorefrontMessage>
  );
}

export function NoRestaurant() {
  return (
    <StorefrontMessage title="There's no restaurant at this address" titleRef={focusAfterMove}>
      <title>Not found</title>
    </StorefrontMessage>
  );
}

export function NoStore() {
  return (
    <StorefrontMessage title="There's no store at this address" titleRef={focusAfterMove}>
      <title>Not found</title>
      <Link to="/">See all stores</Link>
    </StorefrontMessage>
  );
}

/** What to show in place of a page that couldn't be read. It stays while it is `retrying`. */
export function LoadProblem({ retrying, onRetry }: { retrying: boolean; onRetry: () => void }) {
  return (
    <StorefrontMessage title="This page didn't load" titleRef={focusAfterMove}>
      <title>This page didn&rsquo;t load</title>
      <p role="status">{retrying ? 'Trying again…' : 'Check your connection and try again.'}</p>
      <Button onClick={onRetry}>Try again</Button>
    </StorefrontMessage>
  );
}
