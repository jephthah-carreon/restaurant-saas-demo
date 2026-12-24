import type { Health } from './health-query';

type RunStatus = Health['jobs'][number]['status'];

export const runStatusNames: Record<RunStatus, string> = {
  running: 'Running',
  succeeded: 'Succeeded',
  failed: 'Failed',
  stopped: 'Cut short',
};

export const limitNames: Record<string, string> = {
  'app-wide': 'Every request',
  'sign-in': 'Sign-in',
  'demo-sign-in': 'Demo sign-in',
  'demo-admin': 'Demo admin accounts',
  'visitor-restaurants': 'Restaurants made by visitors',
  uploads: 'Photo uploads',
  quotes: 'Cart prices',
  checkout: 'Orders placed',
  refunds: 'Refunds',
  'live-connections': 'Live connections',
};

/** "EmailDeliveryJob" → "Email delivery". */
export function jobName(job: string) {
  const words = job
    .replace(/Job$/, '')
    .replace(/(?<=[a-z])(?=[A-Z])/g, ' ')
    .toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

/** A whole number of seconds in its largest sensible unit: "15 seconds", "2 hours". */
export function duration(seconds: number) {
  const [size, unit] =
    seconds >= 86_400
      ? [86_400, 'day']
      : seconds >= 3600
        ? [3600, 'hour']
        : seconds >= 60
          ? [60, 'minute']
          : [1, 'second'];
  const count = Math.floor(seconds / size);
  return `${count} ${unit}${count === 1 ? '' : 's'}`;
}
