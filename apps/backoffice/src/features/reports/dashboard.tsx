import { useSession } from '../../shared/session-provider';
import { Cards } from './cards';
import { FigureList, KeyFigures } from './figures';
import { comparedWith, type PeriodSearch } from './period';
import { ReportFrame } from './report-frame';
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
  return (
    <ReportFrame
      title="Sales"
      query={dashboardQuery(storeId, period)}
      period={period}
      onPeriodChange={onPeriodChange}
    >
      {(data, isPrevious) => (
        <>
          {data.currencies.map((sales) => (
            <CurrencySection
              key={sales.currency}
              sales={sales}
              step={data.trendStep}
              against={
                // The numbers still shown while another period loads aren't about that one.
                isPrevious || period.period === 'custom'
                  ? null
                  : comparedWith[period.period ?? 'today']
              }
              isOnly={data.currencies.length === 1}
            />
          ))}
          <TopProducts storeId={storeId} period={period} />
        </>
      )}
    </ReportFrame>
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
