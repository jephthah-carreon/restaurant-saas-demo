import { Button } from '@demo/ui/button';
import { useLayoutEffect, useRef } from 'react';

/** `ids` with the one at `index` moved by `step` places. */
export function moved(ids: readonly string[], index: number, step: 1 | -1): string[] {
  return ids
    .filter((_, other) => other !== index)
    .toSpliced(index + step, 0, ...ids.slice(index, index + 1));
}

/** Moves a row one place at a time, by mouse or keyboard. */
export function MoveButtons({
  name,
  place,
  index,
  count,
  disabled,
  onMove,
}: {
  name: string;
  /** Where the row is, when it can be in more than one list. */
  place?: string;
  index: number;
  count: number;
  disabled: boolean;
  onMove: (step: 1 | -1) => void;
}) {
  const pressed = useRef<HTMLElement>(null);
  const suffix = place ? ` in ${place}` : '';

  // The browser drops focus from a row that moves in the page, so the pressed button takes it back.
  useLayoutEffect(() => {
    pressed.current?.focus();
    pressed.current = null;
  }, [index]);

  return (
    <>
      {([-1, 1] as const).map((step) => (
        <Button
          key={step}
          variant="secondary"
          focusableWhenDisabled
          aria-label={`Move ${name} ${step < 0 ? 'up' : 'down'}${suffix}`}
          disabled={disabled || index + step < 0 || index + step >= count}
          onClick={(event) => {
            pressed.current = event.currentTarget;
            onMove(step);
          }}
        >
          <span aria-hidden="true">{step < 0 ? '↑' : '↓'}</span>
        </Button>
      ))}
    </>
  );
}
