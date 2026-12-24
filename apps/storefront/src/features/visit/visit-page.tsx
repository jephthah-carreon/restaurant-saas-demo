import { StorefrontMessage } from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { RefusedError } from '../../shared/api';
import { LoadProblem, Loading } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';

// Only these two, so the link can't lead anywhere else.
const places: Record<string, string> = {
  manage: '/demo/start?persona=owner&next=%2Fmanage%2F',
};

/** Lets this browser into a visitor's own restaurant with the code from the admin app's link (D1.2m), then goes in. */
export function VisitPage({ code, to }: { code: string; to: string }) {
  const { data, errorUpdateCount, isFetching, refetch } = useQuery({
    queryKey: ['visit', code],
    queryFn: async () => {
      // Without the API client: it asks for a token first, and nothing here answers before the code does.
      const response = await fetch(
        new Request(new URL('/api/auth/visit', window.location.origin), {
          method: 'POST',
          headers: { 'X-Visit-Code': code },
        }),
      );
      if (!response.ok && response.status !== 404) {
        throw new RefusedError(response.status);
      }

      return response.ok;
    },
    enabled: code !== '',
    gcTime: 0,
    refetchOnWindowFocus: false,
  });

  useEffect(() => {
    if (data) {
      window.location.replace(places[to] ?? '/');
    }
  }, [data, to]);

  if (code === '' || data === false) {
    return (
      <StorefrontMessage title="This link doesn’t work any more" titleRef={focusAfterMove}>
        <title>Link expired</title>
        <p>A link opens for one minute. Go back to the admin app and open the restaurant again.</p>
      </StorefrontMessage>
    );
  }

  return data === undefined && errorUpdateCount > 0 ? (
    <LoadProblem retrying={isFetching} onRetry={() => void refetch()} />
  ) : (
    <Loading />
  );
}
