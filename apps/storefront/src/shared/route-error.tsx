import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { LoadProblem } from './load-problem';

/** What a page shows when it failed while rendering. */
export function RouteError() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const retry = () => {
    // The page failed on what it had read, so all of it is dropped and read again.
    void queryClient.resetQueries();
    void router.invalidate();
  };
  return <LoadProblem retrying={false} onRetry={retry} />;
}
