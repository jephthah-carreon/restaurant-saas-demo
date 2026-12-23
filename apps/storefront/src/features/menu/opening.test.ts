import { expect, test } from 'vitest';
import { openingText } from './opening';

const closed = (opensAt: string | null) => ({
  slug: 'chicago',
  name: 'Chicago',
  timeZone: 'America/Chicago',
  isOpen: false,
  opensAt,
});
// Wednesday 10 PM in Chicago.
const now = new Date('2026-12-24T04:00:00Z');

test('a closed store opens on a day of its own clock', () => {
  expect(openingText(closed('2026-12-25T01:00:00Z'), now)).toMatch(
    /^Closed\. Opens Thursday 7:00\sPM CST$/,
  );
});

test('the same weekday next week has its date', () => {
  expect(openingText(closed('2026-12-30T17:00:00Z'), now)).toMatch(
    /^Closed\. Opens Wednesday, December 30 11:00\sAM CST$/,
  );
});

test('a store without opening hours is closed', () => {
  expect(openingText(closed(null), now)).toBe('Closed');
});
