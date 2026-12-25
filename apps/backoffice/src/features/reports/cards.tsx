import { formatMoney } from '@demo/ui/money';
import type { ReactNode } from 'react';
import { rate } from './rate';
import type { CurrencySales } from './reports-query';

/** What isn't sales: tips, what went back, and the taxes, which belong to somebody else. */
export function Cards({ sales: { figures, taxes } }: { sales: CurrencySales }) {
  const count = figures.refundCount;
  return (
    <div className="grid gap-4 sm:grid-cols-3">
      <Card title="Tips" amount={formatMoney(figures.tips)}>
        <p>Less what was given back</p>
      </Card>
      <Card title="Refunds" amount={formatMoney(figures.refunds)}>
        {count === 0 ? (
          <p>No money went back</p>
        ) : (
          <>
            <p>For items, without tax</p>
            <p>Money went back {count === 1 ? 'once' : `${count} times`}</p>
          </>
        )}
      </Card>
      <Card title="Tax" amount={formatMoney(figures.tax)}>
        <ul>
          {taxes.map((tax) => (
            <li key={`${tax.code} ${tax.rate}`} className="flex justify-between gap-3">
              <span>
                {tax.name} {rate.format(tax.rate)}
              </span>
              <span className="tabular-nums">{formatMoney(tax.tax)}</span>
            </li>
          ))}
        </ul>
      </Card>
    </div>
  );
}

function Card({ title, amount, children }: { title: string; amount: string; children: ReactNode }) {
  return (
    <section
      aria-label={title}
      className="border-border flex flex-col gap-1 rounded-lg border p-4 text-xs"
    >
      <h3 className="text-muted-foreground text-sm">{title}</h3>
      <p className="text-lg font-semibold">{amount}</p>
      <div className="text-muted-foreground">{children}</div>
    </section>
  );
}
