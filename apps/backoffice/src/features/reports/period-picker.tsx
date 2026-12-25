import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { periodNames, rangeProblem, type PeriodName, type PeriodSearch } from './period';

/** Chooses the period of a page. The store is chosen in the store switcher, as everywhere. */
export function PeriodPicker({
  value,
  onChange,
}: {
  value: PeriodSearch;
  onChange: (value: PeriodSearch) => void;
}) {
  // Choosing ends when the page goes to another period, also by the back button.
  const page = JSON.stringify(value);
  const [choosingOn, setChoosingOn] = useState<string | null>(null);
  const period = choosingOn === page ? 'custom' : (value.period ?? 'today');

  function choose(next: PeriodName) {
    setChoosingOn(next === 'custom' ? page : null);
    if (next !== 'custom') {
      onChange(next === 'today' ? {} : { period: next });
    }
  }

  return (
    <div className="flex flex-wrap items-start gap-4 print:hidden">
      <Field.Root>
        <Field.Label>Period</Field.Label>
        <Field.Select value={period} onChange={(event) => choose(event.target.value as PeriodName)}>
          {Object.entries(periodNames).map(([key, name]) => (
            <option key={key} value={key}>
              {name}
            </option>
          ))}
        </Field.Select>
      </Field.Root>
      {period === 'custom' ? (
        <DaysForm
          from={value.from ?? ''}
          to={value.to ?? ''}
          onApply={(days) => {
            setChoosingOn(null);
            onChange({ period: 'custom', ...days });
          }}
        />
      ) : null}
    </div>
  );
}

const schema = z
  .object({ from: z.string().min(1, 'Choose a day.'), to: z.string().min(1, 'Choose a day.') })
  .superRefine(({ from, to }, context) => {
    const message = from && to ? rangeProblem(from, to) : null;
    if (message) {
      context.addIssue({ code: 'custom', path: ['to'], message });
    }
  });

function DaysForm({
  from,
  to,
  onApply,
}: {
  from: string;
  to: string;
  onApply: (days: { from: string; to: string }) => void;
}) {
  const form = useForm({ resolver: zodResolver(schema), values: { from, to } });
  const { errors } = form.formState;

  return (
    <form
      noValidate
      onSubmit={(event) => void form.handleSubmit(onApply)(event)}
      className="flex flex-wrap items-start gap-4"
    >
      <Field.Root error={errors.from?.message}>
        <Field.Label>From</Field.Label>
        <Field.Control type="date" {...form.register('from', { deps: ['to'] })} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.to?.message}>
        <Field.Label>To</Field.Label>
        <Field.Control type="date" {...form.register('to')} />
        <Field.Error />
      </Field.Root>
      <Button type="submit" className="sm:mt-[1.625rem]">
        Show
      </Button>
    </form>
  );
}
