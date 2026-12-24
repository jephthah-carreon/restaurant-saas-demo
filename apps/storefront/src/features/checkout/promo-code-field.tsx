import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { formatMoney } from '@demo/ui/money';
import type { Ref } from 'react';
import type { Quote } from '../cart/quote-query';

type Promo = NonNullable<Quote['promo']>;

/** A code as typed, and whether it counts in the price. */
export interface PromoEntry {
  text: string;
  isApplied: boolean;
}

export const noPromo: PromoEntry = { text: '', isApplied: false };

export const appliedCode = ({ text, isApplied }: PromoEntry) => (isApplied ? text.trim() : null);

export function PromoCodeField({
  entry: { text, isApplied },
  onEntry,
  promo,
  problem,
  inputRef,
}: {
  entry: PromoEntry;
  onEntry: (entry: PromoEntry) => void;
  /** What the price now says about the code. */
  promo: Promo | null;
  problem: string | null;
  inputRef: Ref<HTMLInputElement>;
}) {
  const refusal = problem ?? (isApplied && promo ? reasonOf(promo) : null);
  const apply = () => onEntry({ text, isApplied: text.trim() !== '' });

  return (
    <Field.Root error={refusal ?? undefined}>
      <Field.Label>Promo code (optional)</Field.Label>
      <div className="flex gap-2">
        <Field.Control
          ref={inputRef}
          className="min-w-0 flex-1"
          autoComplete="off"
          autoCapitalize="characters"
          spellCheck={false}
          maxLength={40}
          value={text}
          // Another code is another price, so it has to be applied again.
          onChange={({ target }) => onEntry({ text: target.value, isApplied: false })}
          onKeyDown={(event) => {
            if (event.key === 'Enter') {
              // It would pay otherwise.
              event.preventDefault();
              apply();
            }
          }}
        />
        <Button
          variant="secondary"
          onClick={(event) => {
            if (isApplied) {
              onEntry(noPromo);
              event.currentTarget.closest('div')?.querySelector('input')?.focus();
            } else {
              apply();
            }
          }}
        >
          {isApplied ? 'Remove' : 'Apply'}
        </Button>
      </div>
      <div role="status" className="text-sm">
        {isApplied && promo && !promo.problem ? `${promo.code} is applied.` : null}
        <Field.Error />
      </div>
    </Field.Root>
  );
}

function reasonOf({ problem, minimum }: Promo) {
  switch (problem) {
    case 'notStarted':
      return 'This code doesn’t work yet.';
    case 'ended':
      return 'This code has ended.';
    case 'usedUp':
      return 'This code has been used up.';
    case 'belowMinimum':
      return minimum
        ? `This code needs items for ${formatMoney(minimum)} or more.`
        : 'Your items don’t come to enough for this code.';
    case null:
      return null;
    default:
      return 'This code isn’t valid here.';
  }
}
