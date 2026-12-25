import { formatMoney, type Money } from '@demo/ui/money';
import type { SalesFigures } from './reports-query';

const count = new Intl.NumberFormat();

/** The figures to look at first, each with the days before. */
export function KeyFigures({
  figures,
  before,
  against,
}: {
  figures: SalesFigures;
  before: SalesFigures | null;
  /** What `before` is, in words; null to leave that out. */
  against: string | null;
}) {
  const hasBefore = before !== null && (before.orders > 0 || before.netSales.amount !== 0);
  return (
    <section aria-label="Key figures" className="flex flex-col gap-2">
      <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Tile
          name="Net sales"
          value={formatMoney(figures.netSales)}
          change={hasBefore && changeText(figures.netSales.amount, before.netSales.amount)}
          meaning="Items sold, less discounts and refunds, without tax."
        />
        <Tile
          name="Orders"
          value={count.format(figures.orders)}
          change={hasBefore && changeText(figures.orders, before.orders)}
          meaning="Paid orders. Cancelled ones don't count."
        />
        <Tile
          name="Average order"
          value={figures.averageOrder ? formatMoney(figures.averageOrder) : '–'}
          change={
            hasBefore && changeText(figures.averageOrder?.amount, before.averageOrder?.amount)
          }
          meaning="Net sales for each order."
        />
        <Tile
          name="Total collected"
          value={formatMoney(figures.collected)}
          change={hasBefore && changeText(figures.collected.amount, before.collected.amount)}
          meaning="Net sales with tax, tips and fees."
        />
      </dl>
      {before && against ? (
        <p className="text-muted-foreground text-sm">
          {hasBefore ? `Compared with ${against}.` : `No sales to compare with: ${against}.`}
        </p>
      ) : null}
    </section>
  );
}

function Tile({
  name,
  value,
  change,
  meaning,
}: {
  name: string;
  value: string;
  change: string | null | false;
  meaning: string;
}) {
  return (
    <div className="border-border flex flex-col gap-1 rounded-lg border p-4">
      <dt className="text-muted-foreground text-sm">{name}</dt>
      <dd className="text-2xl font-semibold">{value}</dd>
      {change ? <dd className="text-sm font-medium">{change}</dd> : null}
      <dd className="text-muted-foreground text-xs">{meaning}</dd>
    </div>
  );
}

const percent = new Intl.NumberFormat(undefined, { style: 'percent', maximumFractionDigits: 0 });

/** How much more or less it is than before. Against nothing, or less than nothing, a percentage says nothing. */
export function changeText(now: number | undefined, before: number | undefined) {
  if (now === undefined || before === undefined || before <= 0) {
    return 'Nothing to compare with';
  }

  const change = (now - before) / before;
  return Math.abs(change) < 0.005
    ? 'About the same'
    : `${change > 0 ? '▲ Up' : '▼ Down'} ${percent.format(Math.abs(change))}`;
}

/** How the figures follow from one another. */
export function FigureList({ figures }: { figures: SalesFigures }) {
  return (
    <section aria-label="How it adds up" className="flex flex-col gap-3">
      <h3 className="font-semibold">How it adds up</h3>
      <dl className="border-border divide-border max-w-2xl divide-y rounded-lg border text-sm">
        <Row
          name="Gross sales"
          amount={figures.grossSales}
          meaning="Items with their choices, before discounts."
        />
        <Row
          name="Discounts"
          amount={less(figures.discounts)}
          meaning="Taken off by a promo code or by staff."
        />
        <Row
          name="Refunds"
          amount={less(figures.refunds)}
          meaning="Given back for items, on the day it was given back."
        />
        <Row name="Net sales" amount={figures.netSales} isSum />
        <Row name="Tax" amount={figures.tax} meaning="Less what was given back." />
        <Row name="Tips" amount={figures.tips} meaning="Less what was given back." />
        <Row
          name="Fees"
          amount={figures.fees}
          meaning="Delivery fees and surcharges, less what was given back."
        />
        <Row name="Total collected" amount={figures.collected} isSum />
      </dl>
    </section>
  );
}

const less = ({ amount, currency }: Money): Money => ({
  amount: amount === 0 ? 0 : -amount,
  currency,
});

function Row({
  name,
  amount,
  meaning,
  isSum = false,
}: {
  name: string;
  amount: Money;
  meaning?: string;
  isSum?: boolean;
}) {
  return (
    <div
      className={`grid grid-cols-[1fr_auto] items-baseline gap-x-4 px-4 py-2.5 ${isSum ? 'bg-muted font-semibold' : ''}`}
    >
      <dt>{name}</dt>
      <dd className="tabular-nums">{formatMoney(amount)}</dd>
      {meaning ? <dd className="text-muted-foreground col-span-2 text-xs">{meaning}</dd> : null}
    </div>
  );
}
