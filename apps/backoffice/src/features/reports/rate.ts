/** A tax rate, such as 8.25%, with as many decimals as one can have. */
export const rate = new Intl.NumberFormat(undefined, {
  style: 'percent',
  maximumFractionDigits: 4,
});
