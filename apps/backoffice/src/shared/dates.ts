const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' });

/** An API date-time as a date. */
export function instant(value: unknown) {
  return new Date(String(value));
}

/** An API date-time in the reader's own language and time zone. */
export function shortDateTime(value: unknown) {
  return dateTime.format(instant(value));
}

const time = new Intl.DateTimeFormat(undefined, { timeStyle: 'short' });

/** The time of an API date-time, in the reader's own language and time zone. */
export function shortTime(value: unknown) {
  return time.format(typeof value === 'number' ? value : instant(value));
}

const zoned = new Intl.DateTimeFormat(undefined, {
  year: 'numeric',
  month: 'short',
  day: 'numeric',
  hour: 'numeric',
  minute: '2-digit',
  timeZoneName: 'short',
});

/** As `shortDateTime`, naming the reader's time zone, for something that happens on a store's own clock. */
export function zonedDateTime(value: unknown) {
  return zoned.format(instant(value));
}

const zonedClock = new Intl.DateTimeFormat(undefined, {
  hour: 'numeric',
  minute: '2-digit',
  timeZoneName: 'short',
});

/** As `zonedDateTime`, without the day. */
export function zonedTime(value: unknown) {
  return zonedClock.format(instant(value));
}

/** The day of an API date-time, in the reader's own language and time zone. */
export function shortDate(value: unknown) {
  return date.format(instant(value));
}

/** The text with its first letter in upper case. */
export function capitalized(text: string) {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

const calendarDay = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeZone: 'UTC' });

/** An API date without a time, such as "2026-12-24", which is the same day for every reader. */
export function shortDay(value: string) {
  return calendarDay.format(new Date(value));
}

const clock = new Intl.DateTimeFormat(undefined, { timeStyle: 'short', timeZone: 'UTC' });

/** A whole hour on a store's clock, 0 to 23, as the reader writes times. */
export function clockHour(hour: number) {
  return clock.format(Date.UTC(2000, 0, 1, hour));
}

const calendarMonth = new Intl.DateTimeFormat(undefined, {
  month: 'short',
  year: 'numeric',
  timeZone: 'UTC',
});

/** The month of an API date, such as "Dec 2026". */
export function shortMonth(value: string) {
  return calendarMonth.format(new Date(value));
}

const month = new Intl.DateTimeFormat(undefined, { month: 'short', timeZone: 'UTC' });

/** As `shortMonth`, without the year. */
export function monthOnly(value: string) {
  return month.format(new Date(value));
}

const monthDay = new Intl.DateTimeFormat(undefined, {
  month: 'short',
  day: 'numeric',
  timeZone: 'UTC',
});

/** As `shortDay`, without the year. */
export function dayOfMonth(value: string) {
  return monthDay.format(new Date(value));
}

const weekdayDate = new Intl.DateTimeFormat(undefined, {
  weekday: 'short',
  month: 'short',
  day: 'numeric',
  year: 'numeric',
  timeZone: 'UTC',
});

/** As `shortDay`, with the day of the week. */
export function dayName(value: string) {
  return weekdayDate.format(new Date(value));
}
