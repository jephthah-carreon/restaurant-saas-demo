import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type PromoCodes = BackofficeSchemas['PromoCodesResponse'];
export type PromoCode = BackofficeSchemas['PromoCodeResponse'];

/** As many as a restaurant can have. */
export const maxPromoCodes = 20;

export function promoCodesQuery() {
  return queryOptions({
    queryKey: ['promo-codes'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/promo-codes')),
  });
}
