import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type StoreTaxes = BackofficeSchemas['StoreTaxesResponse'];
export type StoreTax = BackofficeSchemas['StoreTaxResponse'];
export type TaxRate = BackofficeSchemas['TaxRateResponse'];
export type ReceiptText = NonNullable<StoreTaxes['receipt']>;
export type TaxKind = BackofficeSchemas['TaxCategoryKind'];

/** What a tax can apply to, as the page names it. */
export const taxKinds: { id: TaxKind; name: string }[] = [
  { id: 'preparedFood', name: 'Food and drinks made here' },
  { id: 'softDrink', name: 'Canned and bottled soft drinks' },
  { id: 'deliveryFee', name: 'Delivery fees' },
  { id: 'surcharge', name: 'Surcharges' },
];

export function taxesQuery(storeId: string) {
  return queryOptions({
    queryKey: ['taxes', storeId] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/stores/{storeId}/taxes', {
          params: { path: { storeId } },
        }),
      ),
  });
}
