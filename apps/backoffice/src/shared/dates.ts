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

/** The day of an API date-time, in the reader's own language and time zone. */
export function shortDate(value: unknown) {
  return date.format(instant(value));
}
