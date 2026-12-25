import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { z } from 'zod';
import { backoffice, read } from '../../shared/api';

export type Comparison = BackofficeSchemas['ComparisonResponse'];
export type WayFigures = BackofficeSchemas['WayResponse'];
export type Way = WayFigures['way'];

export const reportNames = { days: 'Sales by day', products: 'Products', taxes: 'Taxes' } as const;
export type ComparedReport = keyof typeof reportNames;

/** Which comparison the page shows, as its address has it. */
export interface ComparisonSearch {
  report?: ComparedReport;
  years?: 3;
}

const reports = Object.keys(reportNames) as [ComparedReport, ...ComparedReport[]];

const schema = z.object({
  report: z.enum(reports).exclude(['days']).optional().catch(undefined),
  years: z.literal(3).optional().catch(undefined),
});

/** The comparison in an address; what isn't one, or is what the page starts with, is left out. */
export function readComparison(search: Record<string, unknown>): ComparisonSearch {
  const { report, years } = schema.parse(search);
  return { ...(report ? { report } : {}), ...(years ? { years } : {}) };
}

export const databaseQuery = queryOptions({
  queryKey: ['performance', 'database'] as const,
  queryFn: async () => read(await backoffice.GET('/api/backoffice/performance')),
  networkMode: 'always',
});

/** The last comparison of a report, read again every second while it runs. */
export function comparisonQuery(report: ComparedReport, years: number) {
  return queryOptions({
    queryKey: ['performance', 'comparison', report, years] as const,
    queryFn: async () =>
      read(
        await backoffice.GET('/api/backoffice/performance/comparison', {
          params: { query: { report, years } },
        }),
      ),
    networkMode: 'always',
    refetchInterval: ({ state }) => (state.data?.state === 'running' ? 1000 : false),
  });
}

export async function startComparison({
  report,
  years,
}: {
  report: ComparedReport;
  years: number;
}) {
  return read(
    await backoffice.POST('/api/backoffice/performance/comparison', { body: { report, years } }),
  );
}
