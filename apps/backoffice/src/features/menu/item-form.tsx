import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { backoffice } from '../../shared/api';
import { Choices } from '../../shared/choices';
import { stillOnMenu } from './still-on-menu';
import { ItemGroups } from './item-groups';
import { ItemImage } from './item-image';
import {
  itemField,
  itemSchema,
  itemValues,
  tags,
  type ItemOutput,
  type ItemValues,
} from './item-schema';
import { menuQuery, tagNames, type Menu, type MenuItem } from './menu-query';
import { FormProblem, StaleBanner } from '../../shared/use-save';
import { useWrite } from '../../shared/use-write';
import { useMenuSave } from './use-save';

const tagOptions = tags.map((id) => ({ id, name: tagNames[id] }));

/** Adds an item, or changes `item`. A shared demo restaurant's name and description are there to read. */
export function ItemForm({
  item,
  menu,
  onSaved,
}: {
  item: MenuItem | null;
  menu: Menu;
  onSaved: (saved: MenuItem) => Promise<void>;
}) {
  const [current, setCurrent] = useState(item);
  const form = useForm<ItemValues, unknown, ItemOutput>({
    resolver: zodResolver(itemSchema),
    defaultValues: itemValues(item, menu),
  });
  const { save, stale, reload } = useMenuSave(
    form,
    itemField,
    "Couldn't save the item. Try again.",
  );
  const upload = useWrite();
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(
    async ({ price, description, categoryIds, image, ...values }) => {
      const body = {
        ...values,
        description: description || null,
        categoryIds: stillOnMenu(categoryIds, menu),
        basePrice: { amount: price, currency: menu.currency },
        imageId: image?.id ?? null,
        presetImageKey: image?.presetKey ?? null,
      };
      await save<MenuItem>(
        () =>
          current
            ? backoffice.PUT('/api/backoffice/menu/items/{menuItemId}', {
                params: { path: { menuItemId: current.id }, header: { 'If-Match': current.etag } },
                body,
              })
            : backoffice.POST('/api/backoffice/menu/items', { body }),
        onSaved,
      );
    },
  );

  function show(fresh: Menu) {
    if (!current) {
      const groups = new Set(fresh.modifierGroups.map(({ id }) => id));
      form.setValue(
        'modifierGroups',
        form
          .getValues('modifierGroups')
          .filter(({ modifierGroupId }) => groups.has(modifierGroupId)),
      );
      form.setFocus('name');
      return true;
    }

    const found = fresh.items.find(({ id }) => id === current.id);
    if (found) {
      setCurrent(found);
      upload.setMessage(undefined);
      form.reset(itemValues(found, fresh), { keepFieldsRef: true });
      form.setFocus('name');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>{current ? `Edit ${current.name}` : 'Add an item'}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="item"
          isNew={!current}
          onReload={() =>
            void reload(
              menuQuery(),
              show,
              'This item is no longer on the menu. Close this to see what is.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Name</Field.Label>
        <Field.Control
          autoComplete="off"
          readOnly={menu.textLocked}
          className="read-only:bg-muted"
          {...form.register('name')}
        />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.description?.message}>
        <Field.Label>Description</Field.Label>
        <Field.Textarea
          rows={3}
          readOnly={menu.textLocked}
          className="read-only:bg-muted"
          {...form.register('description')}
        />
        <Field.Error />
      </Field.Root>
      <ItemImage form={form} menu={menu} upload={upload} />
      <Field.Root error={errors.price?.message}>
        <Field.Label>Price ({menu.currency})</Field.Label>
        <Field.Control inputMode="decimal" autoComplete="off" {...form.register('price')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.taxCategoryId?.message}>
        <Field.Label>Tax category</Field.Label>
        <Field.Select {...form.register('taxCategoryId')}>
          {menu.taxCategories.map(({ id, name }) => (
            <option key={id} value={id}>
              {name}
            </option>
          ))}
        </Field.Select>
        <Field.Error />
      </Field.Root>
      {menu.categories.length > 0 ? (
        <Controller
          control={form.control}
          name="categoryIds"
          render={({ field }) => (
            <Choices
              legend="Categories"
              options={menu.categories}
              value={field.value}
              onChange={field.onChange}
            />
          )}
        />
      ) : null}
      <Controller
        control={form.control}
        name="dietaryTags"
        render={({ field }) => (
          <Choices
            legend="Dietary"
            options={tagOptions}
            value={field.value}
            onChange={field.onChange}
          />
        )}
      />
      {menu.modifierGroups.length > 0 || current?.modifierGroups.length ? (
        <ItemGroups form={form} menu={menu} isCombo={current?.kind === 'combo'} />
      ) : null}
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale || upload.busy}>
          {isSubmitting ? 'Saving…' : current ? 'Save item' : 'Add item'}
        </Button>
      </div>
    </form>
  );
}
