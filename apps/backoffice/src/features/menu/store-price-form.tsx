import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { formatMoney, majorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { optionalPriceSchema } from './price';
import { findEntry, storeMenuQuery, type StoreMenu, type StoreMenuEntry } from './store-menu-query';
import { FormProblem, StaleBanner } from '../../shared/use-save';
import { useMenuSave } from './use-save';

const schema = z.object({ price: optionalPriceSchema, isHidden: z.boolean() });

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;

const formField = (field: string) =>
  field === 'price' || field === 'priceDelta' ? 'price' : undefined;

const valuesOf = ({ own, isHidden }: StoreMenuEntry): Values => ({
  price: own ? majorUnits(own.amount) : '',
  isHidden,
});

/** Sets or clears the store's price for an item or option, and whether the store hides it. */
export function StorePriceForm({
  menu: { storeId, storeName, currency },
  entry,
  onSaved,
}: {
  menu: StoreMenu;
  entry: StoreMenuEntry;
  onSaved: () => Promise<void>;
}) {
  const [current, setCurrent] = useState(entry);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(entry),
  });
  const { save, stale, reload } = useMenuSave(
    form,
    formField,
    `Couldn't save ${entry.name}. Try again.`,
  );
  const { errors, isSubmitting } = form.formState;
  const { kind, id, name, etag, sortOrder } = current;
  const isItem = kind === 'item';

  const submit = form.handleSubmit(async ({ price: amount, isHidden }) => {
    const price = amount === null ? null : { amount, currency };
    const header = { 'If-Match': etag };
    await save<unknown>(
      () =>
        isItem
          ? backoffice.PUT('/api/backoffice/stores/{storeId}/menu/items/{menuItemId}', {
              params: { path: { storeId, menuItemId: id }, header },
              body: { price, isHidden, sortOrder },
            })
          : backoffice.PUT('/api/backoffice/stores/{storeId}/menu/options/{modifierOptionId}', {
              params: { path: { storeId, modifierOptionId: id }, header },
              body: { priceDelta: price, isHidden },
            }),
      onSaved,
    );
  });

  function show(fresh: StoreMenu) {
    const found = findEntry(fresh, current);
    if (found) {
      setCurrent(found);
      form.reset(valuesOf(found), { keepFieldsRef: true });
      form.setFocus('price');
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
          thing={isItem ? 'item' : 'option'}
          onReload={() =>
            void reload(
              storeMenuQuery(storeId),
              show,
              'This is no longer on the menu. Close this to see what is.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.price?.message}>
        <Field.Label>
          {isItem ? 'Price here' : 'Adds here'} ({currency})
        </Field.Label>
        <Field.Control inputMode="decimal" autoComplete="off" {...form.register('price')} />
        <Field.Hint>Leave empty to use the base price, {formatMoney(current.base)}.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" className="size-5" {...form.register('isHidden')} />
        Hide it at this store
      </label>
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save'}
        </Button>
      </div>
    </form>
  );
}
