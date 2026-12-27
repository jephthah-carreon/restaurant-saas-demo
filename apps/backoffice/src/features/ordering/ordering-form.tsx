import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { useSession } from '../../shared/session-provider';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { orderingQuery, type StoreOrdering } from './ordering-query';

// The API's rules: each slot length divides an hour.
const slotLengths = [10, 15, 20, 30, 60];

const wholeNumber = (min: number, max: number, message: string) =>
  z
    .string()
    .trim()
    .regex(/^\d+$/, message)
    .transform(Number)
    .pipe(z.number().min(min, message).max(max, message));

const schema = z.object({
  webPickup: z.boolean(),
  webScheduledPickup: z.boolean(),
  webDelivery: z.boolean(),
  webTable: z.boolean(),
  posDineIn: z.boolean(),
  posPickup: z.boolean(),
  kioskDineIn: z.boolean(),
  kioskPickup: z.boolean(),
  prepMinutes: wholeNumber(5, 120, 'Enter from 5 to 120 minutes.'),
  slotMinutes: z.string().transform(Number),
  ordersPerSlot: wholeNumber(1, 100, 'Enter from 1 to 100 orders.'),
});

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;
type Switch = { [K in keyof Values]: Values[K] extends boolean ? K : never }[keyof Values];

const inStore = [
  {
    source: 'POS',
    switches: [
      ['posDineIn', 'Dine-in'],
      ['posPickup', 'Takeaway'],
    ],
  },
  {
    source: 'Kiosk',
    switches: [
      ['kioskDineIn', 'Dine-in'],
      ['kioskPickup', 'Takeaway'],
    ],
  },
] as const;

const valuesOf = (ordering: StoreOrdering): Values => ({
  webPickup: ordering.webPickup,
  webScheduledPickup: ordering.webScheduledPickup,
  webDelivery: ordering.webDelivery,
  webTable: ordering.webTable,
  posDineIn: ordering.posDineIn,
  posPickup: ordering.posPickup,
  kioskDineIn: ordering.kioskDineIn,
  kioskPickup: ordering.kioskPickup,
  prepMinutes: String(ordering.prepMinutes),
  slotMinutes: String(ordering.slotMinutes),
  ordersPerSlot: String(ordering.ordersPerSlot),
});

/** The fields that show their own problem; one about a switch shows above the form. */
const formField = (field: string) =>
  (['prepMinutes', 'slotMinutes', 'ordersPerSlot'] as const).find((name) => name === field);

/** A store's order types by source, its preparation time and its pickup slots. */
export function OrderingForm({
  ordering,
  onSaving,
  onSaved,
}: {
  ordering: StoreOrdering;
  onSaving: () => void;
  onSaved: () => void;
}) {
  const { storeId, canChange } = ordering;
  const planDelivers = useSession().me.features.includes('delivery');
  const queryClient = useQueryClient();
  const [etag, setEtag] = useState(ordering.etag);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(ordering),
  });
  const query = orderingQuery(storeId);
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't save the ordering settings. Try again.",
    refreshes: query.queryKey,
  });
  const [pickup, delivery, table] = useWatch({
    control: form.control,
    name: ['webPickup', 'webDelivery', 'webTable'],
  });
  const { errors, isSubmitting } = form.formState;

  function show(fresh: StoreOrdering) {
    setEtag(fresh.etag);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
  }

  function showReloaded(fresh: StoreOrdering) {
    show(fresh);
    form.setFocus('webPickup');
    return true;
  }

  const submit = form.handleSubmit(async (body) => {
    onSaving();
    await save(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/ordering', {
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

  const checkbox = (name: Switch, label: string) => (
    <label key={name} className="flex items-center gap-3">
      <input type="checkbox" className="size-5" {...form.register(name)} />
      {label}
    </label>
  );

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
        <fieldset className="flex flex-col gap-3">
          <legend className="mb-3 font-medium">Online</legend>
          {!pickup && !(delivery && planDelivers) && !table ? (
            <Banner.Warning>
              Online ordering is off: customers can only read the menu.
            </Banner.Warning>
          ) : null}
          <label className="flex items-center gap-3">
            <input
              type="checkbox"
              className="size-5"
              {...form.register('webPickup', {
                onChange: (event: { target: { checked: boolean } }) => {
                  if (!event.target.checked) {
                    form.setValue('webScheduledPickup', false);
                  }
                },
              })}
            />
            Pickup
          </label>
          <label className="ml-8 flex items-center gap-3">
            <input
              type="checkbox"
              className="size-5"
              {...form.register('webScheduledPickup')}
              disabled={!pickup}
            />
            Let customers choose a pickup time
          </label>
          {planDelivers ? (
            checkbox('webDelivery', 'Delivery')
          ) : (
            <p className="text-muted-foreground">
              Delivery is not in this restaurant&rsquo;s plan.
            </p>
          )}
          {checkbox('webTable', 'Table orders with a QR code')}
        </fieldset>
        {inStore.map(({ source, switches }) => (
          <fieldset key={source} className="flex flex-col gap-3">
            <legend className="mb-3 font-medium">{source}</legend>
            {switches.map(([name, label]) => checkbox(name, label))}
          </fieldset>
        ))}
        <Field.Root error={errors.prepMinutes?.message}>
          <Field.Label>Preparation time (minutes)</Field.Label>
          <Field.Control inputMode="numeric" autoComplete="off" {...form.register('prepMinutes')} />
          <Field.Hint>
            How long an order takes to make. Pickup times shown to customers start from it.
          </Field.Hint>
          <Field.Error />
        </Field.Root>
        <Field.Root error={errors.slotMinutes?.message}>
          <Field.Label>Pickup slot length</Field.Label>
          <Field.Select {...form.register('slotMinutes')}>
            {slotLengths.map((minutes) => (
              <option key={minutes} value={minutes}>
                {minutes} minutes
              </option>
            ))}
          </Field.Select>
          <Field.Error />
        </Field.Root>
        <Field.Root error={errors.ordersPerSlot?.message}>
          <Field.Label>Orders per slot</Field.Label>
          <Field.Control
            inputMode="numeric"
            autoComplete="off"
            {...form.register('ordersPerSlot')}
          />
          <Field.Hint>
            A slot with this many scheduled orders is full, and customers choose another time.
          </Field.Hint>
          <Field.Error />
        </Field.Root>
        {canChange ? (
          <Button type="submit" className="self-start" disabled={isSubmitting || stale}>
            {isSubmitting ? 'Saving…' : 'Save ordering settings'}
          </Button>
        ) : null}
      </fieldset>
    </form>
  );
}
