import { useRouter } from '@tanstack/react-router';
import { LoadProblem } from './load-problem';

/** What a page shows when it failed while rendering. */
export function RouteError() {
  const router = useRouter();
  return <LoadProblem retrying={false} onRetry={() => void router.invalidate()} />;
}
