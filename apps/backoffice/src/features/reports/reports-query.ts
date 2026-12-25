import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';
import type { PeriodSearch } from './period';

export type Dashboard = BackofficeSchemas['DashboardResponse'];
export type CurrencySales = BackofficeSchemas['CurrencySalesResponse'];
export type SalesFigures = BackofficeSchemas['SalesFiguresResponse'];
export type TrendPoint = BackofficeSchemas['TrendPointResponse'];

export type TopProducts = BackofficeSchemas['TopProductsResponse'];
export type ProductAmounts = BackofficeSchemas['ProductAmountsResponse'];
export type ProductOrder = 'netSales' | 'quantity';
/** A combo as the items in it, or as one product. */
export type ComboCounting = 'parts' | 'whole';

const asked = (storeId: string | null, period: PeriodSearch) => ({
  ...period,
  ...(storeId ? { stores: storeId } : {}),
});

const kept = {
  // As long as the server keeps an answer.
  staleTime: 30_000,
  networkMode: 'always',
  placeholderData: keepPreviousData,
} as const;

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
    ...kept,
  });
}

/** What sold the most in a period, for each currency. */
export function topProductsQuery(
  storeId: string | null,
  period: PeriodSearch,
  by: ProductOrder,
  combos: ComboCounting,
) {
  return queryOptions({
    queryKey: ['reports', 'top-products', storeId, period, by, combos] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/top-products', {
          params: { query: { ...asked(storeId, period), by, combos } },
        }),
      ),
    ...kept,
  });
}

/** The sales of each trading day. */
export function dayReportQuery(storeId: string | null, period: PeriodSearch) {
  return queryOptions({
    queryKey: ['reports', 'days', storeId, period] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/sales-by-day', {
          params: { query: asked(storeId, period) },
        }),
      ),
    ...kept,
  });
}

/** The sales of each item. */
export function productReportQuery(
  storeId: string | null,
  period: PeriodSearch,
  combos: ComboCounting,
) {
  return queryOptions({
    queryKey: ['reports', 'products', storeId, period, combos] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/products', {
          params: { query: { ...asked(storeId, period), combos } },
        }),
      ),
    ...kept,
  });
}

/** What was charged of each tax. */
export function taxReportQuery(storeId: string | null, period: PeriodSearch) {
  return queryOptions({
    queryKey: ['reports', 'taxes', storeId, period] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/taxes', {
          params: { query: asked(storeId, period) },
        }),
      ),
    ...kept,
  });
}

/** What went back and what was taken off. */
export function refundReportQuery(storeId: string | null, period: PeriodSearch) {
  return queryOptions({
    queryKey: ['reports', 'refunds', storeId, period] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/reports/refunds', {
          params: { query: asked(storeId, period) },
        }),
      ),
    ...kept,
  });
}
