import { Banner } from '@demo/ui/banner';
import { useQuery } from '@tanstack/react-query';
import { useRef } from 'react';
import { ProblemError } from '../../shared/api';
import { shortDay } from '../../shared/dates';
import { useSession } from '../../shared/session-provider';
import { StoreProblem } from '../../shared/store-page';
import { Cards } from './cards';
import { ChangesNote } from './changes-note';
import { FigureList, KeyFigures } from './figures';
import { comparedWith, type PeriodSearch } from './period';
import { PeriodPicker } from './period-picker';
import { dashboardQuery, type CurrencySales, type Dashboard as Sales } from './reports-query';
import { SalesTrend } from './sales-trend';
import { Splits } from './splits';
import { TopProducts } from './top-products';
import { WeekHours } from './week-hours';

/** How the stores are doing, on the first page of the back office (D12.2). */
export function Dashboard({
  period,
  onPeriodChange,
}: {
  period: PeriodSearch;
  onPeriodChange: (period: PeriodSearch) => void;
}) {
  const { storeId } = useSession();
  const heading = useRef<HTMLHeadingElement>(null);
  const { data, error, isFetching, isPlaceholderData, refetch } = useQuery(
    dashboardQuery(storeId, period),
  );
  const isLost = error instanceof ProblemError && (error.status === 403 || error.status === 404);

  return (
    <section aria-labelledby="sales" className="flex max-w-5xl flex-col gap-6">
      <h2 id="sales" ref={heading} tabIndex={-1} className="text-xl font-semibold outline-none">
        Sales
      </h2>
      <PeriodPicker value={period} onChange={onPeriodChange} />
      {error && (isLost || !data || isPlaceholderData) ? (
        <StoreProblem
          error={error}
          isFetching={isFetching}
          focusHeading={() => heading.current?.focus()}
          onRetry={() => void refetch()}
        />
      ) : data ? (
        <div aria-busy={isPlaceholderData} className="flex flex-col gap-6">
          {error ? (
            <Banner.Warning>
              Couldn&rsquo;t read the sales again, so these may be out of date.
            </Banner.Warning>
          ) : null}
          <Period sales={data} isLoading={isPlaceholderData} />
          {data.currencies.map((sales) => (
            <CurrencySection
              key={sales.currency}
              sales={sales}
              step={data.trendStep}
              against={
                // The numbers still shown while another period loads aren't about that one.
                isPlaceholderData || period.period === 'custom'
                  ? null
                  : comparedWith[period.period ?? 'today']
              }
              isOnly={data.currencies.length === 1}
            />
          ))}
          <TopProducts storeId={storeId} period={period} />
        </div>
      ) : (
        <p role="status">Loading the sales…</p>
      )}
    </section>
  );
}

function Period({ sales, isLoading }: { sales: Sales; isLoading: boolean }) {
  return (
    <div>
      <p role="status">
        {isLoading
          ? 'Loading the sales…'
          : sales.from === sales.to
            ? shortDay(sales.from)
            : `${shortDay(sales.from)} to ${shortDay(sales.to)}`}
      </p>
      <ChangesNote at={sales.changesUpTo} />
    </div>
  );
}

function CurrencySection({
  sales,
  step,
  against,
  isOnly,
}: {
  sales: CurrencySales;
  step: Sales['trendStep'];
  against: string | null;
  isOnly: boolean;
}) {
  const { figures, before, trend, currency } = sales;
  const hasSales = figures.orders > 0 || figures.refundCount > 0;
  return (
    <div className="flex flex-col gap-6">
      {isOnly ? null : <h3 className="text-lg font-semibold">In {currency}</h3>}
      <KeyFigures figures={figures} before={before} against={against} />
      {hasSales ? (
        <>
          <SalesTrend points={trend} step={step} currency={currency} />
          <FigureList figures={figures} />
          <Splits sales={sales} />
          <Cards sales={sales} />
          {step === 'hour' || sales.byHour.length === 0 ? null : (
            <WeekHours hours={sales.byHour} currency={currency} />
          )}
        </>
      ) : (
        <p className="border-border text-muted-foreground rounded-lg border border-dashed p-8 text-center">
          Nothing was sold in this period. An order counts here as soon as it is paid.
        </p>
      )}
    </div>
  );
}
