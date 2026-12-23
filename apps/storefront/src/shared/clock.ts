/** The date at a store: "January 4, 2027". */
export const longDay = (time: string, timeZone: string) =>
  new Intl.DateTimeFormat(undefined, { timeZone, dateStyle: 'long' }).format(new Date(time));

/** The time of day on a store's clock: "1:30 PM". */
export const clock = (time: string, timeZone: string) =>
  new Intl.DateTimeFormat(undefined, { timeZone, hour: 'numeric', minute: '2-digit' }).format(
    new Date(time),
  );
