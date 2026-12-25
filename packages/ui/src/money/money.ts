export type Money = { amount: number; currency: string };

/** Each currency reads as it does at home, so an Australian menu shows "$12.50" and not "A$12.50". */
const locales: Record<string, string> = { USD: 'en-US', AUD: 'en-AU', NZD: 'en-NZ' };

const formatters = new Map<string, Intl.NumberFormat>();

function formatterFor(currency: string) {
  let formatter = formatters.get(currency);
  if (!formatter) {
    formatter = new Intl.NumberFormat(locales[currency] ?? 'en', { style: 'currency', currency });
    formatters.set(currency, formatter);
  }

  return formatter;
}

/** An API amount, which is in minor units, as people read it: "$12.50". */
export function formatMoney({ amount, currency }: Money) {
  return formatterFor(currency).format(amount / 100);
}

const shortFormatters = new Map<string, Intl.NumberFormat>();

/** An API amount in as little room as an axis has: "$950", "$7.50", "$12.5K", "$1.2M". */
export function formatMoneyShort({ amount, currency }: Money) {
  if (Math.abs(amount) < 100_000) {
    return formatMoney({ amount, currency }).replace(/\.00$/, '');
  }

  let formatter = shortFormatters.get(currency);
  if (!formatter) {
    formatter = new Intl.NumberFormat(locales[currency] ?? 'en', {
      style: 'currency',
      currency,
      notation: 'compact',
      minimumFractionDigits: 0,
      maximumFractionDigits: 1,
    });
    shortFormatters.set(currency, formatter);
  }

  return formatter.format(amount / 100);
}

/** Minor units as the text of a price field: "12.50". */
export function majorUnits(minor: number) {
  return (minor / 100).toFixed(2);
}

/** The minor units typed into a price field, or null when the text isn't a price of up to seven digits and two decimals. */
export function parseMinorUnits(text: string) {
  const match = /^(\d{1,7})(?:\.(\d{1,2}))?$/.exec(text.trim());
  return match ? Number(match[1]) * 100 + Number((match[2] ?? '').padEnd(2, '0')) : null;
}
