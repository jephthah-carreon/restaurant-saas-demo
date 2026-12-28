import { Banner } from '@demo/ui/banner';
import { useQuery, type QueryKey, type UseQueryOptions } from '@tanstack/react-query';
import { useRef, type ReactNode } from 'react';
import { ProblemError } from '../../shared/api';
import { shortDay } from '../../shared/dates';
import { StoreProblem } from '../../shared/store-page';
import { ChangesNote } from './changes-note';
import type { PeriodSearch } from './period';
import { PeriodPicker } from './period-picker';

interface Answer {
  from: string;
  to: string;
  changesUpTo: unknown;
}

/** Figures for a period: the choice of it, its days, up to when changes are counted, and what the read came to. */
export function ReportFrame<T extends Answer, TKey extends QueryKey>({
  title,
  query,
  period,
  onPeriodChange,
  choices,
  children,
}: {
  title: string;
  query: UseQueryOptions<T, Error, T, TKey>;
  period: PeriodSearch;
  onPeriodChange: (period: PeriodSearch) => void;
  /** What else there is to choose for this report. */
  choices?: ReactNode;
  /** `isPrevious` while the figures are still those of the period or store before. */
  children: (data: T, isPrevious: boolean) => ReactNode;
}) {
  const heading = useRef<HTMLHeadingElement>(null);
  const { data, error, isFetching, isPlaceholderData, refetch } = useQuery(query);
  const isLost = error instanceof ProblemError && (error.status === 403 || error.status === 404);

  return (
    <section aria-labelledby="report" className="flex max-w-5xl flex-col gap-6">
      <h2 id="report" ref={heading} tabIndex={-1} className="text-xl font-semibold outline-none">
        {title}
      </h2>
      <PeriodPicker value={period} onChange={onPeriodChange} />
      {choices}
      {error && (isLost || !data || isPlaceholderData) ? (
        <StoreProblem
          error={error}
          isFetching={isFetching}
          focusHeading={() => heading.current?.focus()}
          onRetry={() => void refetch()}
        >
          {error instanceof ProblemError && error.status === 429 ? (
            <>Too many reports were read just now. Try again in a minute.</>
          ) : (
            <>The sales didn&rsquo;t load. Check your connection and try again.</>
          )}
        </StoreProblem>
      ) : data ? (
        <div aria-busy={isPlaceholderData} className="flex flex-col gap-6">
          {error ? (
            <Banner.Warning>
              Couldn&rsquo;t read the sales again, so these may be out of date.
            </Banner.Warning>
          ) : null}
          <div>
            <p role="status">
              {isPlaceholderData
                ? 'Loading the sales…'
                : data.from === data.to
                  ? shortDay(data.from)
                  : `${shortDay(data.from)} to ${shortDay(data.to)}`}
            </p>
            <ChangesNote at={data.changesUpTo} />
          </div>
          {children(data, isPlaceholderData)}
        </div>
      ) : (
        <p role="status">Loading the sales…</p>
      )}
    </section>
  );
}
