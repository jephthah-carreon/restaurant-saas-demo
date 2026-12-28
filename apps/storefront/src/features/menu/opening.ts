import type { StorefrontStore } from './menu-query';

/** Whether a store is open, or when it opens on its own clock: "Closed. Opens Wednesday 11:00 AM CST". */
export function openingText({ isOpen, opensAt, timeZone }: StorefrontStore, now = new Date()) {
  if (isOpen) {
    return 'Open now';
  }

  if (typeof opensAt !== 'string') {
    return 'Closed';
  }

  const opens = new Date(opensAt);
  const write = (date: Date, options: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat(undefined, { timeZone, ...options }).format(date);
  const weekday = { weekday: 'long' } as const;
  const date = { ...weekday, month: 'long', day: 'numeric' } as const;
  const isNextWeek =
    opens.getTime() - now.getTime() > 6.5 * 86_400_000 ||
    (write(opens, weekday) === write(now, weekday) && write(opens, date) !== write(now, date));
  const time = write(opens, { hour: 'numeric', minute: '2-digit', timeZoneName: 'short' });
  return `Closed. Opens ${write(opens, isNextWeek ? date : weekday)} ${time}`;
}
