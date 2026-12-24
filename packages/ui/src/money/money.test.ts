import { expect, test } from 'vitest';
import { formatMoney, formatMoneyShort, majorUnits, parseMinorUnits } from './money';

test.each([
  [1250, 'USD', '$12.50'],
  [123456, 'AUD', '$1,234.56'],
  [5, 'NZD', '$0.05'],
  [-250, 'USD', '-$2.50'],
  [0, 'USD', '$0.00'],
])('%i minor units of %s read as %s', (amount, currency, text) => {
  expect(formatMoney({ amount, currency })).toBe(text);
});

test.each([
  [0, 'USD', '$0'],
  [95000, 'USD', '$950'],
  [8640, 'USD', '$86.40'],
  [-250, 'NZD', '-$2.50'],
  [1250000, 'AUD', '$12.5K'],
  [-250000, 'USD', '-$2.5K'],
  [123456789, 'NZD', '$1.2M'],
])('%i minor units of %s fit an axis as %s', (amount, currency, text) => {
  expect(formatMoneyShort({ amount, currency })).toBe(text);
});

test('an amount fills a price field without a symbol or separators', () => {
  expect(majorUnits(123456)).toBe('1234.56');
  expect(majorUnits(5)).toBe('0.05');
});

test.each([
  ['12.50', 1250],
  [' 12.5 ', 1250],
  ['0.29', 29],
  ['1.15', 115],
  ['1234', 123400],
])('%s typed into a price field is %i minor units', (text, minor) => {
  expect(parseMinorUnits(text)).toBe(minor);
});

test.each(['', '12.505', '-1', '1,000', '$5', 'abc', '.', '1e3', '99999999999'])(
  '%s is not a price',
  (text) => {
    expect(parseMinorUnits(text)).toBeNull();
  },
);
