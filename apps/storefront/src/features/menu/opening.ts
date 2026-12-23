import type { StorefrontStore } from './menu-query';

/** Whether a store is open, or when it opens on its own clock: "Closed. Opens Wednesday 11:00 AM CST". */
export function openingText({ isOpen, opensAt, timeZone }: StorefrontStore) {
  if (isOpen) {
    return 'Open now';
  }

  if (typeof opensAt !== 'string') {
    return 'Closed';
  }

  const opens = new Date(opensAt);
  const day = new Intl.DateTimeFormat(undefined, { timeZone, weekday: 'long' }).format(opens);
  const time = new Intl.DateTimeFormat(undefined, {
    timeZone,
    hour: 'numeric',
    minute: '2-digit',
    timeZoneName: 'short',
  }).format(opens);
  return `Closed. Opens ${day} ${time}`;
}
