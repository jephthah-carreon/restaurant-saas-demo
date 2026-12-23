import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useController, useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { Choices } from '../../shared/choices';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { taxesQuery, taxKinds, type StoreTax, type StoreTaxes } from './taxes-query';

const percentMessage = 'Enter a rate from 0 to 50%, with up to 4 decimals.';

const schemaFrom = (today: string) =>
  z.object({
    percent: z
      .string()
      .trim()
      .regex(/^\d{1,2}(\.\d{1,4})?$/, percentMessage)
      .transform(Number)
      .refine((percent) => percent <= 50, percentMessage),
    // "yyyy-MM-dd" texts sort as dates do.
    from: z.string().refine((date) => date >= today, 'Choose today or a later date.'),
    appliesTo: z
      .array(z.enum(taxKinds.map(({ id }) => id)))
      .min(1, 'Choose at least one thing this tax applies to.'),
  });

type Schema = ReturnType<typeof schemaFrom>;
type Values = z.input<Schema>;

function valuesOf({ current, scheduled }: StoreTax, today: string): Values {
  const rate = current ?? scheduled[0];
  return {
    percent: String(rate?.percent ?? ''),
    from: today,
    appliesTo: taxKinds.flatMap(({ id }) => (rate?.appliesTo.includes(id) ? [id] : [])),
  };
}

const formField = (field: string) =>
  field === 'percent' || field === 'from' || field.startsWith('appliesTo')
    ? field === 'percent' || field === 'from'
      ? field
      : 'appliesTo'
    : undefined;

/** Changes a tax's rate, and what it applies to, from today or a later date. */
export function TaxRateForm({
  taxes: { storeId, storeName, etag: openedEtag, today },
  tax: { code, name },
  tax,
  onSaved,
}: {
  taxes: StoreTaxes;
  tax: StoreTax;
  onSaved: () => Promise<void>;
}) {
  const [etag, setEtag] = useState(openedEtag);
  const [schema] = useState(() => schemaFrom(today));
  const form = useForm<Values, unknown, z.output<Schema>>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(tax, today),
  });
  const query = taxesQuery(storeId);
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: `Couldn't save ${name}. Try again.`,
    refreshes: query.queryKey,
  });
  const { field: appliesTo } = useController({ control: form.control, name: 'appliesTo' });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit((values) =>
    save<unknown>(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/taxes/rates', {
          params: { path: { storeId }, header: { 'If-Match': etag } },
          body: { code, ...values },
        }),
      onSaved,
    ),
  );

  function show(fresh: StoreTaxes) {
    const found = fresh.taxes.find((row) => row.code === code);
    if (found) {
      setEtag(fresh.etag);
      form.reset(valuesOf(found, fresh.today), { keepFieldsRef: true });
      form.setFocus('percent');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>
        {name} at {storeName}
      </Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="store's taxes"
          onReload={() =>
            void reload(
              query,
              show,
              'The store no longer charges this tax. Close this to see what it does.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.percent?.message}>
        <Field.Label>Rate (%)</Field.Label>
        <Field.Control inputMode="decimal" autoComplete="off" {...form.register('percent')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.from?.message}>
        <Field.Label>Starts on</Field.Label>
        <Field.Control type="date" min={today} {...form.register('from')} />
        <Field.Hint>
          The store&rsquo;s own date. Sales before it keep today&rsquo;s rate.
        </Field.Hint>
        <Field.Error />
      </Field.Root>
      <Choices
        legend="Applies to"
        options={taxKinds}
        value={appliesTo.value}
        onChange={appliesTo.onChange}
        error={errors.appliesTo?.message}
      />
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save'}
        </Button>
      </div>
    </form>
  );
}
