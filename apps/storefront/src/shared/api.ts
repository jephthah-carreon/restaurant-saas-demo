import { createStorefrontClient } from '@demo/api-client/storefront';
import { QueryClient } from '@tanstack/react-query';

export const storefront = createStorefrontClient();

/** The API refused a read. */
export class RefusedError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`The API answered ${status}.`);
    this.name = 'RefusedError';
    this.status = status;
  }
}

export function read<T>({ data, response }: { data?: T | undefined; response: Response }): T {
  if (data === undefined) {
    throw new RefusedError(response.status);
  }

  return data;
}

/** What a read answers, or null when there is nothing at the address. */
export function readOrNull<T>(answer: { data?: T | undefined; response: Response }) {
  return answer.response.status === 404 ? null : read(answer);
}

/** Tries once more after a lost connection or a server fault, never after a refusal. */
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 10_000,
        retry: (failures, error) =>
          !(error instanceof RefusedError && error.status < 500) && failures < 1,
      },
    },
  });
}
