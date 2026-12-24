import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useId, useRef } from 'react';
import { useFieldArray, useFormState, useWatch } from 'react-hook-form';
import { z } from 'zod';
import type { StorePaymentSettings } from './payments-query';
import type { PaymentForm } from './store-payment-form';

const maxDates = 40;
const nameMessage = 'Enter a name of up to 40 characters.';
const percentMessage = 'Enter a percent from 0.01 to 25, with up to 2 decimals.';

/** The surcharge as typed; `null` out of it when the store has none, whatever is still in its fields. */
export const surchargeSchema = z
  .object({
    isOn: z.boolean(),
    name: z.string().trim(),
    percent: z.string().trim(),
    onSundays: z.boolean(),
    dates: z.array(z.object({ date: z.string() })),
  })
  .superRefine(({ isOn, name, percent, onSundays, dates }, context) => {
    if (!isOn) {
      return;
    }

    const refuse = (path: (string | number)[], message: string) =>
      context.addIssue({ code: 'custom', path, message });
    if (name.length < 1 || name.length > 40) {
      refuse(['name'], nameMessage);
    }

    if (!/^\d{1,2}(\.\d{1,2})?$/.test(percent) || Number(percent) <= 0 || Number(percent) > 25) {
      refuse(['percent'], percentMessage);
    }

    if (!onSundays && dates.length === 0) {
      refuse(['onSundays'], 'Choose Sundays, or add a holiday.');
    }

    dates.forEach(({ date }, index) => {
      if (date === '') {
        refuse(['dates', index, 'date'], 'Enter a date.');
      } else if (dates.findIndex((other) => other.date === date) < index) {
        refuse(['dates', index, 'date'], 'This date is already in the list.');
      }
    });
  })
  .transform(({ isOn, name, percent, onSundays, dates }) =>
    isOn
      ? { name, percent: Number(percent), onSundays, dates: dates.map(({ date }) => date) }
      : null,
  );

type SurchargeValues = z.input<typeof surchargeSchema>;

export const surchargeValuesOf = ({ surcharge }: StorePaymentSettings): SurchargeValues => ({
  isOn: surcharge !== null,
  name: surcharge?.name ?? '',
  percent: surcharge ? String(surcharge.percent) : '',
  onSundays: surcharge?.onSundays ?? false,
  dates: surcharge?.dates.map((date) => ({ date })) ?? [],
});

/** A store's surcharge on Sundays and holidays. */
export function SurchargeFields({
  form: { control, register, trigger },
  canChange,
}: {
  form: PaymentForm;
  canChange: boolean;
}) {
  const { errors, isSubmitted } = useFormState({ control, name: 'surcharge' });
  const isOn = useWatch({ control, name: 'surcharge.isOn' });
  const { fields, append, remove } = useFieldArray({ control, name: 'surcharge.dates' });
  const addButton = useRef<HTMLButtonElement>(null);
  const daysProblemId = useId();
  const problems = errors.surcharge;
  /** The days are checked together, so one that changes can put another right. */
  const recheckDays = () => {
    if (isSubmitted) {
      void trigger(['surcharge.onSundays', 'surcharge.dates']);
    }
  };
  const daysProblem = problems?.onSundays?.message;

  return (
    <fieldset className="flex flex-col gap-4">
      <legend className="mb-2 font-medium">Surcharge</legend>
      <label className="flex items-center gap-3">
        <input type="checkbox" className="size-5" {...register('surcharge.isOn')} />
        Add a surcharge on some days
      </label>
      {isOn ? (
        <>
          <p className="text-sm text-muted-foreground">
            Customers see it on the menu and at checkout on the days it applies, by the
            store&rsquo;s own date. The Taxes page says whether it is taxed.
          </p>
          <Field.Root error={problems?.name?.message}>
            <Field.Label>Surcharge name</Field.Label>
            <Field.Control autoComplete="off" {...register('surcharge.name')} />
            <Field.Hint>Such as Sunday surcharge. Don&rsquo;t call it a tax.</Field.Hint>
            <Field.Error />
          </Field.Root>
          <Field.Root error={problems?.percent?.message}>
            <Field.Label>Surcharge (%)</Field.Label>
            <Field.Control
              inputMode="decimal"
              autoComplete="off"
              {...register('surcharge.percent')}
            />
            <Field.Hint>Of the items, before delivery, tip and tax.</Field.Hint>
            <Field.Error />
          </Field.Root>
          <fieldset
            className="flex flex-col gap-3"
            aria-describedby={daysProblem ? daysProblemId : undefined}
          >
            <legend className="mb-2 text-sm font-medium">Applies on</legend>
            <label className="flex items-center gap-3">
              <input
                type="checkbox"
                className="size-5"
                {...register('surcharge.onSundays', { onChange: recheckDays })}
              />
              Every Sunday
            </label>
            {fields.map(({ id }, index) => (
              <div key={id} className="flex flex-wrap items-start gap-3">
                <Field.Root error={problems?.dates?.[index]?.date?.message}>
                  <Field.Label>{`Holiday ${index + 1}`}</Field.Label>
                  <Field.Control
                    type="date"
                    {...register(`surcharge.dates.${index}.date`, { onChange: recheckDays })}
                  />
                  <Field.Error />
                </Field.Root>
                {canChange ? (
                  <Button
                    variant="ghost"
                    className="mt-6"
                    aria-label={`Remove holiday ${index + 1}`}
                    onClick={() => {
                      remove(index);
                      recheckDays();
                      addButton.current?.focus();
                    }}
                  >
                    Remove
                  </Button>
                ) : null}
              </div>
            ))}
            {canChange ? (
              <Button
                ref={addButton}
                variant="secondary"
                className="self-start"
                disabled={fields.length >= maxDates}
                focusableWhenDisabled
                onClick={() => {
                  append({ date: '' }, { focusName: `surcharge.dates.${fields.length}.date` });
                  recheckDays();
                }}
              >
                Add a holiday
              </Button>
            ) : null}
            {daysProblem ? (
              <p id={daysProblemId} role="alert" className="text-sm text-destructive">
                {daysProblem}
              </p>
            ) : null}
          </fieldset>
        </>
      ) : null}
    </fieldset>
  );
}
