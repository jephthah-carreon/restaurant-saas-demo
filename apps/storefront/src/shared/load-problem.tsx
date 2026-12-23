import { Button } from '@demo/ui/button';
import { StorefrontMessage } from '@demo/ui/storefront';
import { Link } from '@tanstack/react-router';
import { RefusedError } from './api';

export function Loading() {
  return (
    <StorefrontMessage title="Loading…">
      <title>Loading…</title>
    </StorefrontMessage>
  );
}

/** What to show in place of a page that couldn't be read. */
export function LoadProblem({
  error,
  notFound,
  onRetry,
}: {
  error: Error;
  notFound: 'restaurant' | 'store';
  onRetry: () => void;
}) {
  if (error instanceof RefusedError && error.status === 404) {
    return (
      <StorefrontMessage title={`There's no ${notFound} at this address`}>
        <title>Not found</title>
        {notFound === 'store' ? <Link to="/">See all stores</Link> : null}
      </StorefrontMessage>
    );
  }

  return (
    <StorefrontMessage title="This page didn't load">
      <title>This page didn&rsquo;t load</title>
      <p>Check your connection and try again.</p>
      <Button onClick={onRetry}>Try again</Button>
    </StorefrontMessage>
  );
}
