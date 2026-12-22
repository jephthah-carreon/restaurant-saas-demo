import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { useForm } from 'react-hook-form';
import { backoffice } from '../../shared/api';
import type { StoreMenuEntry } from './store-menu-query';
import { FormProblem } from '../../shared/use-save';
import { useMenuSave } from './use-save';

const hourMs = 3_600_000;

/** Durations rather than a clock time, which could be read in the store's time zone or in the reader's. */
const durations = [
  { hours: '', label: 'Until someone puts it back in stock' },
  { hours: '1', label: 'For 1 hour' },
  { hours: '2', label: 'For 2 hours' },
  { hours: '4', label: 'For 4 hours' },
  { hours: '24', label: 'For 24 hours' },
];

const hoursFromNow = (hours: number) => new Date(Date.now() + hours * hourMs).toISOString();

const noField = () => undefined;

/** Marks an item or option sold out at the store, for a while or until someone says otherwise. */
export function SoldOutForm({
  storeId,
  entry: { kind, id, name },
  onSaved,
}: {
  storeId: string;
  entry: StoreMenuEntry;
  onSaved: () => Promise<void>;
}) {
  const form = useForm({ defaultValues: { hours: '' } });
  const { save } = useMenuSave(form, noField, `Couldn't mark ${name} sold out. Try again.`);
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async ({ hours }) => {
    const body = {
      until: hours ? hoursFromNow(Number(hours)) : null,
    };
    await save<unknown>(
      () =>
        kind === 'item'
          ? backoffice.PUT('/api/backoffice/stores/{storeId}/menu/items/{menuItemId}/sold-out', {
              params: { path: { storeId, menuItemId: id } },
              body,
            })
          : backoffice.PUT(
              '/api/backoffice/stores/{storeId}/menu/options/{modifierOptionId}/sold-out',
              { params: { path: { storeId, modifierOptionId: id } }, body },
            ),
      onSaved,
    );
  });

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>{name} is sold out</Dialog.Title>
      <FormProblem message={errors.root?.message} />
      <Field.Root>
        <Field.Label>For how long</Field.Label>
        <Field.Select {...form.register('hours')}>
          {durations.map(({ hours, label }) => (
            <option key={hours} value={hours}>
              {label}
            </option>
          ))}
        </Field.Select>
      </Field.Root>
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Saving…' : 'Mark sold out'}
        </Button>
      </div>
    </form>
  );
}
