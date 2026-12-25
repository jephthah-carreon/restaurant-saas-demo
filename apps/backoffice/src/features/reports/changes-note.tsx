import { instant, shortTime, zonedDateTime } from '../../shared/dates';

/** Up to when changes to orders are in the figures (D12.1 (6)). `at` is the API's time, null while there is none. */
export function ChangesNote({ at }: { at: unknown }) {
  return (
    <p className="text-muted-foreground text-sm">
      {at === null
        ? 'Days before yesterday are still being added up. Look again in a few minutes.'
        : `Includes changes up to ${isToday(instant(at)) ? shortTime(at) : zonedDateTime(at)}.`}
    </p>
  );
}

const isToday = (at: Date) => at.toDateString() === new Date().toDateString();
