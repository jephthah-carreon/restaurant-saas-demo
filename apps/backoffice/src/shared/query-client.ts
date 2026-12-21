import { QueryClient } from '@tanstack/react-query';
import { ProblemError, SessionEndedError } from './api';

/** The app's query client. It tries once more after a lost connection or a server fault, never after a refusal. */
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        // Long enough that a page does not read again what its loader just read.
        staleTime: 10_000,
        retry: (failures, error) => !isRefusal(error) && failures < 1,
      },
    },
  });
}

function isRefusal(error: Error) {
  return (
    error instanceof SessionEndedError || (error instanceof ProblemError && error.status < 500)
  );
}
