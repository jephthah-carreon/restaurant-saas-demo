import { QueryClient } from '@tanstack/react-query';
import { SessionEndedError } from './api';

/** The app's query client. A failed read is tried once more, unless the session ended. */
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: (failures, error) => !(error instanceof SessionEndedError) && failures < 1,
      },
    },
  });
}
