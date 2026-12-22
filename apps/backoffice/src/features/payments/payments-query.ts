import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type PaymentSettings = BackofficeSchemas['PaymentSettingsResponse'];
export type StorePaymentSettings = BackofficeSchemas['StorePaymentSettingsResponse'];

export function paymentsQuery() {
  return queryOptions({
    queryKey: ['payments'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/payments')),
  });
}
