import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';
import type { PeriodSearch } from './period';

export type Dashboard = BackofficeSchemas['DashboardResponse'];
export type CurrencySales = BackofficeSchemas['CurrencySalesResponse'];
export type SalesFigures = BackofficeSchemas['SalesFiguresResponse'];
export type TrendPoint = BackofficeSchemas['TrendPointResponse'];

export type TopProducts = BackofficeSchemas['TopProductsResponse'];
export type ProductOrder = 'netSales' | 'quantity';

const asked = (storeId: string | null, period: PeriodSearch) => ({
  ...period,
  ...(storeId ? { stores: storeId } : {}),
});

/** The sales of a period in one store, or in all of the reader's. */
export function dashboardQuery(storeId: string | null, period: PeriodSearch) {
  return queryOptions({
    queryKey: ['reports', 'dashboard', storeId, period] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/dashboard', {
          params: {
            query: { ...asked(storeId, period), compare: period.period !== 'custom' },
          },
        }),
      ),
    // As long as the server keeps an answer.
    staleTime: 30_000,
    networkMode: 'always',
    placeholderData: keepPreviousData,
  });
}

/** What sold the most in a period, for each currency. */
export function topProductsQuery(storeId: string | null, period: PeriodSearch, by: ProductOrder) {
  return queryOptions({
    queryKey: ['reports', 'top-products', storeId, period, by] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/top-products', {
          params: { query: { ...asked(storeId, period), by } },
        }),
      ),
    staleTime: 30_000,
    networkMode: 'always',
    placeholderData: keepPreviousData,
  });
}
