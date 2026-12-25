import { formatMoney, formatMoneyShort } from '@demo/ui/money';
import { TableBox } from '@demo/ui/table-box';
import type { CurrencySales } from './reports-query';

type HourSales = CurrencySales['byHour'][number];

const weekdays = [
  ['monday', 'Mon'],
  ['tuesday', 'Tue'],
  ['wednesday', 'Wed'],
  ['thursday', 'Thu'],
  ['friday', 'Fri'],
  ['saturday', 'Sat'],
  ['sunday', 'Sun'],
] as const;

/** One hue, light to dark. Even the darkest is light enough for the text on it. */
const shades = ['bg-heat-1', 'bg-heat-2', 'bg-heat-3', 'bg-heat-4', 'bg-heat-5', 'bg-heat-6'];

const hourName = new Intl.DateTimeFormat(undefined, { hour: 'numeric', timeZone: 'UTC' });

/**
 * Net sales by hour and weekday, to see when it is busy. Each cell has its amount as text; the colour only helps to find
 * the busy ones.
 */
export function WeekHours({ hours, currency }: { hours: HourSales[]; currency: string }) {
  const amounts = new Map(hours.map((row) => [`${row.weekday} ${row.hour}`, row.netSales.amount]));
  const most = Math.max(...amounts.values());

  return (
    <section aria-label="Busy hours" className="flex min-w-0 flex-col gap-3">
      <h3 className="font-semibold">Busy hours</h3>
      <p className="text-muted-foreground text-sm">
        Net sales by hour and weekday, all weeks of the period together. Each hour stands under its
        trading day, so those after midnight can belong to the day before.
      </p>
      <TableBox title="Busy hours">
        <table className="w-full max-w-3xl min-w-md table-fixed border-separate border-spacing-0.5 text-center text-xs tabular-nums">
          <caption className="sr-only">Net sales by hour and weekday</caption>
          <thead className="text-muted-foreground">
            <tr>
              <th scope="col" className="w-12 text-left font-medium">
                Hour
              </th>
              {weekdays.map(([weekday, name]) => (
                <th key={weekday} scope="col" className="py-1 font-medium">
                  {name}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {tradingHours(hours).map((hour) => (
              <tr key={hour}>
                <th
                  scope="row"
                  className="text-muted-foreground text-left font-normal whitespace-nowrap"
                >
                  {hourName.format(Date.UTC(2000, 0, 1, hour))}
                </th>
                {weekdays.map(([weekday]) => {
                  const amount = amounts.get(`${weekday} ${hour}`) ?? 0;
                  return (
                    <td
                      key={weekday}
                      className={`rounded-sm py-1.5 ${shade(amount, most)}`}
                      title={amount === 0 ? undefined : formatMoney({ amount, currency })}
                    >
                      {amount === 0
                        ? '–'
                        : formatMoneyShort({ amount: Math.round(amount / 100) * 100, currency })}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </TableBox>
    </section>
  );
}

const shade = (amount: number, most: number) =>
  amount > 0 ? shades[Math.ceil((amount / most) * shades.length) - 1] : '';

/** Trading days change in the early morning. A store can choose another hour, and stores together have no single one. */
const dayStart = 4;

/** The hours from the first with sales to the last, in the order of a trading day. */
function tradingHours(hours: HourSales[]) {
  const sold = hours.map(({ hour }) => (hour + 24 - dayStart) % 24);
  const first = Math.min(...sold);
  return Array.from(
    { length: Math.max(...sold) - first + 1 },
    (_, index) => (dayStart + first + index) % 24,
  );
}
