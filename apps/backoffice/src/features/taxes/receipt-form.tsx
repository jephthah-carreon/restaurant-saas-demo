import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { taxesQuery, type StoreTaxes } from './taxes-query';

const schema = z.object({
  title: z.string().trim().min(1, 'Enter a title.').max(40, 'Use up to 40 characters.'),
  taxId: z.string().trim().max(30, 'Use up to 30 characters.'),
});

type Values = z.infer<typeof schema>;

const valuesOf = ({ receipt }: StoreTaxes): Values => ({
  title: receipt?.title ?? '',
  taxId: receipt?.taxId ?? '',
});

const formField = (field: string) => (field === 'title' || field === 'taxId' ? field : undefined);

/** Changes the title and the tax number of a store's receipts. */
export function ReceiptForm({
  taxes,
  onSaved,
}: {
  taxes: StoreTaxes;
  onSaved: () => Promise<void>;
}) {
  const { storeId, storeName } = taxes;
  const [{ etag, receipt }, setShown] = useState(taxes);
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: valuesOf(taxes) });
  const query = taxesQuery(storeId);
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't save the receipts. Try again.",
    refreshes: query.queryKey,
  });
  const { errors, isSubmitting } = form.formState;
  const label = receipt?.taxIdLabel ?? null;

  const submit = form.handleSubmit(({ title, taxId }) =>
    save<unknown>(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/taxes/receipt', {
          params: { path: { storeId }, header: { 'If-Match': etag } },
          body: { title, taxId: label === null || taxId === '' ? null : taxId },
        }),
      onSaved,
    ),
  );

  function show(fresh: StoreTaxes) {
    setShown(fresh);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
    form.setFocus('title');
    return true;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>Receipts at {storeName}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="store's taxes"
          onReload={() => void reload(query, show, 'This store has no receipts to change.')}
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.title?.message}>
        <Field.Label>Title</Field.Label>
        <Field.Control autoComplete="off" {...form.register('title')} />
        <Field.Hint>Orders placed before keep the text they were sold with.</Field.Hint>
        <Field.Error />
      </Field.Root>
      {label === null ? null : (
        <Field.Root error={errors.taxId?.message}>
          <Field.Label>{label}</Field.Label>
          <Field.Control inputMode="numeric" autoComplete="off" {...form.register('taxId')} />
          <Field.Hint>Shown on every receipt. Leave it empty to show none.</Field.Hint>
          <Field.Error />
        </Field.Root>
      )}
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save'}
        </Button>
      </div>
    </form>
  );
}
