const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' });

/** An API date-time in the reader's own language and time zone. */
export function shortDateTime(value: unknown) {
  return dateTime.format(new Date(String(value)));
}

/** The day of an API date-time, in the reader's own language and time zone. */
export function shortDate(value: unknown) {
  return date.format(new Date(String(value)));
}
