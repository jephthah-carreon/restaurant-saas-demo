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

test('an opening more than a week away has its date', () => {
  expect(openingText(closed('2026-03-15T07:15:00Z'), new Date('2026-03-07T18:00:00Z'))).toMatch(
    /^Closed\. Opens Sunday, March 15 2:15\sAM CDT$/,
  );
});

test('a store without opening hours is closed', () => {
  expect(openingText(closed(null), now)).toBe('Closed');
});
