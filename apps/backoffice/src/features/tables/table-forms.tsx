import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { tablesQuery, type StoreTable, type StoreTables } from './tables-query';

const schema = z.object({
  name: z.string().trim().min(1, 'Enter a name.').max(20, 'Use up to 20 characters.'),
});

type Values = z.infer<typeof schema>;

const formField = (field: string) => (field === 'name' ? field : undefined);

export function AddTable({
  storeId,
  onAdded,
}: {
  storeId: string;
  onAdded: (added: StoreTable) => Promise<void>;
}) {
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: { name: '' } });
  const { save } = useSave(form, {
    formField,
    fallback: "Couldn't add the table. Try again.",
    refreshes: tablesQuery(storeId).queryKey,
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit((body) =>
    save(
      () =>
        backoffice.POST('/api/backoffice/stores/{storeId}/tables', {
          params: { path: { storeId } },
          body,
        }),
      async (added) => {
        form.reset();
        await onAdded(added);
      },
    ),
  );

  return (
    <form
      noValidate
      aria-labelledby="add-table"
      onSubmit={(event) => void submit(event)}
      className="flex flex-col gap-4 print:hidden"
    >
      <h2 id="add-table" className="text-xl font-semibold">
        Add a table
      </h2>
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Table name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Hint>What staff call it, such as 12 or Patio 3.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Adding…' : 'Add table'}
        </Button>
      </div>
    </form>
  );
}

export function RenameTable({
  storeId,
  table,
  onSaved,
}: {
  storeId: string;
  table: StoreTable;
  onSaved: (saved: StoreTable) => Promise<void>;
}) {
  const [current, setCurrent] = useState(table);
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { name: table.name },
  });
  const query = tablesQuery(storeId);
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't rename the table. Try again.",
    refreshes: query.queryKey,
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit((body) =>
    save(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/tables/{tableId}', {
          params: {
            path: { storeId, tableId: current.id },
            header: { 'If-Match': current.etag },
          },
          body,
        }),
      onSaved,
    ),
  );

  function show({ tables }: StoreTables) {
    const found = tables.find(({ id }) => id === current.id);
    if (found) {
      setCurrent(found);
      form.reset({ name: found.name }, { keepFieldsRef: true });
      form.setFocus('name');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>Rename table {current.name}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="table"
          onReload={() =>
            void reload(query, show, 'This table is gone. Close this to see the others.')
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Table name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Hint>Its code stays the same, but a printed one shows the old name.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save name'}
        </Button>
      </div>
    </form>
  );
}
