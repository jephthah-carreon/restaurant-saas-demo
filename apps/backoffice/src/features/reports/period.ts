import { z } from 'zod';

/** The periods of the dashboard and the reports, each on the store's own trading days (D12.2). */
export const periodNames = {
  today: 'Today',
  yesterday: 'Yesterday',
  last7Days: 'Last 7 days',
  thisMonth: 'This month',
  lastMonth: 'Last month',
  last12Months: 'Last 12 months',
  custom: 'Days you choose',
} as const;

export type PeriodName = keyof typeof periodNames;

/** What each period is compared with. Days you choose have nothing like them. */
export const comparedWith: Record<Exclude<PeriodName, 'custom'>, string> = {
  today: 'the same day last week, up to the end of this hour',
  yesterday: 'the same day a week earlier',
  last7Days: 'the 7 days before, up to the end of this hour',
  thisMonth: 'the same days of last month, up to the end of this hour',
  lastMonth: 'the month before',
  last12Months: 'the 12 months before, up to the end of this hour',
};

const periods = Object.keys(periodNames) as [PeriodName, ...PeriodName[]];

const day = z.iso.date().optional().catch(undefined);

const schema = z.object({
  period: z.enum(periods).optional().catch(undefined),
  from: day,
  to: day,
});

/** The period in a page's address, so a link or the back button shows the same one. */
export interface PeriodSearch {
  period?: PeriodName;
  from?: string;
  to?: string;
}

/** Reads the period from an address. One that means nothing is today. */
export function readPeriod(search: Record<string, unknown>): PeriodSearch {
  const { period, from, to } = schema.parse(search);
  if (period === 'custom') {
    return from && to && rangeProblem(from, to) === null ? { period, from, to } : {};
  }

  return period && period !== 'today' ? { period } : {};
}

/** What a report's address says: its period, and that combos are counted as one product. */
export interface ReportSearch extends PeriodSearch {
  combos?: 'whole';
}

export function readReportSearch(search: Record<string, unknown>): ReportSearch {
  return withCombos(readPeriod(search), search.combos === 'whole');
}

export function periodOf({ period, from, to }: ReportSearch): PeriodSearch {
  return { ...(period ? { period } : {}), ...(from ? { from } : {}), ...(to ? { to } : {}) };
}

export function withCombos(period: PeriodSearch, areWhole: boolean): ReportSearch {
  return { ...period, ...(areWhole ? { combos: 'whole' } : {}) };
}

const maxDays = 366;

const dayLength = 86_400_000;

/** Why the days can't be asked for, or null when they can. */
export function rangeProblem(from: string, to: string) {
  if (to < from) {
    return "The last day can't be before the first.";
  }

  // Where the day begins first, it is already tomorrow by UTC. The API draws the same line.
  if (Date.parse(to) > Date.now() + dayLength) {
    return "That day hasn't come yet.";
  }

  return (Date.parse(to) - Date.parse(from)) / dayLength >= maxDays
    ? `Choose up to ${maxDays} days.`
    : null;
}
