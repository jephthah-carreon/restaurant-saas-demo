import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import {
  useFieldArray,
  useForm,
  useFormState,
  useWatch,
  type FieldPath,
  type UseFieldArrayReturn,
  type UseFormReturn,
} from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { clockHour, shortDay } from '../../shared/dates';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { hoursQuery, type Day, type StoreHours } from './hours-query';

const days: { day: Day; name: string }[] = [
  { day: 'monday', name: 'Monday' },
  { day: 'tuesday', name: 'Tuesday' },
  { day: 'wednesday', name: 'Wednesday' },
  { day: 'thursday', name: 'Thursday' },
  { day: 'friday', name: 'Friday' },
  { day: 'saturday', name: 'Saturday' },
  { day: 'sunday', name: 'Sunday' },
];

// The API's rules: a day has up to three periods, and a trading day ends by 11:00.
const maxPeriodsPerDay = 3;
const closeoutHours = Array.from({ length: 12 }, (_, hour) => hour);

const time = z.string().regex(/^([01]\d|2[0-3]):[0-5]\d$/, 'Enter a time.');

const schema = z.object({
  closeoutHour: z.string().transform(Number),
  periods: z.array(
    z.object({ day: z.enum(days.map(({ day }) => day)), opensAt: time, closesAt: time }),
  ),
});

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;
type Form = UseFormReturn<Values, unknown, Output>;

const valuesOf = ({ closeoutHour, periods }: StoreHours): Values => ({
  closeoutHour: String(closeoutHour),
  periods: periods.map(({ day, opensAt, closesAt }) => ({ day, opensAt, closesAt })),
});

/** The form's field for one the API names. A day's own problem shows at the period that is one too many. */
function formField(field: string): FieldPath<Values> | undefined {
  const [, index, part] = /^periods\[(\d+)\]\.(day|opensAt|closesAt)$/.exec(field) ?? [];
  if (index !== undefined) {
    return `periods.${Number(index)}.${part === 'closesAt' ? 'closesAt' : 'opensAt'}`;
  }

  return field === 'closeoutHour' ? field : undefined;
}

/** A store's week, day by day, and the hour its trading day ends. */
export function HoursForm({
  hours,
  onSaving,
  onSaved,
}: {
  hours: StoreHours;
  onSaving: () => void;
  onSaved: () => void;
}) {
  const { storeId, canChange, closeoutChange } = hours;
  const queryClient = useQueryClient();
  const [etag, setEtag] = useState(hours.etag);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(hours),
  });
  const query = hoursQuery(storeId);
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't save the opening hours. Try again.",
    refreshes: query.queryKey,
  });
  const periods = useFieldArray({ control: form.control, name: 'periods' });
  const { errors, isSubmitting } = form.formState;

  function show(fresh: StoreHours) {
    setEtag(fresh.etag);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
  }

  function showReloaded(fresh: StoreHours) {
    show(fresh);
    form.setFocus('closeoutHour');
    return true;
  }

  const submit = form.handleSubmit(async (body) => {
    onSaving();
    await save(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/hours', {
          params: { path: { storeId }, header: { 'If-Match': etag } },
          body,
        }),
      (saved) => {
        queryClient.setQueryData(query.queryKey, saved);
        show(saved);
        onSaved();
        return Promise.resolve();
      },
    );
  });

  return (
    <form noValidate onSubmit={(event) => void submit(event)}>
      <fieldset disabled={!canChange} className="flex flex-col gap-6">
        {stale ? (
          <StaleBanner
            thing="store"
            onReload={() =>
              void reload(query, showReloaded, 'This store is no longer one of yours.')
            }
          />
        ) : null}
        <FormProblem message={errors.root?.message} />
        <div className="border-border divide-border flex flex-col divide-y rounded-md border">
          {days.map(({ day, name }) => (
            <DayHours
              key={day}
              day={day}
              name={name}
              form={form}
              periods={periods}
              canChange={canChange}
            />
          ))}
        </div>
        <Field.Root error={errors.closeoutHour?.message}>
          <Field.Label>Trading day ends at</Field.Label>
          <Field.Select {...form.register('closeoutHour')}>
            {closeoutHours.map((hour) => (
              <option key={hour} value={hour}>
                {clockHour(hour)}
              </option>
            ))}
          </Field.Select>
          <Field.Hint>
            Sales after midnight and before this hour count towards the day before. Applies from
            tomorrow&rsquo;s trading day; past sales are unchanged.
          </Field.Hint>
          <Field.Error />
        </Field.Root>
        {closeoutChange ? (
          <p>
            Trading days end at {clockHour(closeoutChange.currentHour)} until the one of{' '}
            {shortDay(closeoutChange.appliesOn)}.
          </p>
        ) : null}
        {canChange ? (
          <Button type="submit" className="self-start" disabled={isSubmitting || stale}>
            {isSubmitting ? 'Saving…' : 'Save opening hours'}
          </Button>
        ) : null}
      </fieldset>
    </form>
  );
}

function DayHours({
  day,
  name,
  form,
  periods: { fields, append, remove },
  canChange,
}: {
  day: Day;
  name: string;
  form: Form;
  periods: UseFieldArrayReturn<Values, 'periods'>;
  canChange: boolean;
}) {
  const group = useRef<HTMLFieldSetElement>(null);
  const rows = fields.flatMap((field, index) =>
    field.day === day ? [{ id: field.id, index }] : [],
  );

  return (
    <fieldset ref={group} tabIndex={-1} className="flex flex-col gap-3 p-4 outline-none">
      <legend className="float-left font-medium">{name}</legend>
      {rows.length === 0 ? <p className="text-muted-foreground clear-left">Closed</p> : null}
      {rows.map(({ id, index }, place) => (
        <PeriodFields
          key={id}
          form={form}
          index={index}
          label={rows.length > 1 ? `${name}, hours ${place + 1}` : name}
          onRemove={
            canChange
              ? () => {
                  remove(index);
                  group.current?.focus();
                }
              : undefined
          }
        />
      ))}
      {canChange && rows.length < maxPeriodsPerDay ? (
        <Button
          variant="secondary"
          className="self-start"
          aria-label={`Add hours on ${name}`}
          onClick={() =>
            append(
              { day, opensAt: '', closesAt: '' },
              { focusName: `periods.${fields.length}.opensAt` },
            )
          }
        >
          Add hours
        </Button>
      ) : null}
    </fieldset>
  );
}

function PeriodFields({
  form: { control, register },
  index,
  label,
  onRemove,
}: {
  form: Form;
  index: number;
  label: string;
  onRemove: (() => void) | undefined;
}) {
  const { errors } = useFormState({ control, name: `periods.${index}` });
  const [opensAt, closesAt] = useWatch({
    control,
    name: [`periods.${index}.opensAt`, `periods.${index}.closesAt`],
  });
  const problems = errors.periods?.[index];

  return (
    <div role="group" aria-label={label} className="clear-left flex flex-wrap items-start gap-3">
      <Field.Root error={problems?.opensAt?.message}>
        <Field.Label>Opens</Field.Label>
        <Field.Control type="time" {...register(`periods.${index}.opensAt`)} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={problems?.closesAt?.message}>
        <Field.Label>Closes</Field.Label>
        <Field.Control type="time" {...register(`periods.${index}.closesAt`)} />
        {closesNextDay(opensAt, closesAt) ? <Field.Hint>The next day</Field.Hint> : null}
        <Field.Error />
      </Field.Root>
      {onRemove ? (
        <Button
          variant="ghost"
          className="mt-6"
          aria-label={`Remove hours: ${label}`}
          onClick={onRemove}
        >
          Remove
        </Button>
      ) : null}
    </div>
  );
}

/** "HH:mm" texts sort as times do. */
const closesNextDay = (opensAt: string, closesAt: string) =>
  opensAt !== '' && closesAt !== '' && closesAt <= opensAt;
