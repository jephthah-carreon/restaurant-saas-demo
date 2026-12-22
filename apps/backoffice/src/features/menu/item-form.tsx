import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { majorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { Choices, stillOnMenu } from './choices';
import { tagNames, type DietaryTag, type Menu, type MenuItem } from './menu-query';
import { priceSchema } from './price';
import { StaleBanner, useSave } from './use-save';

const tags = Object.keys(tagNames) as DietaryTag[];
const tagOptions = tags.map((id) => ({ id, name: tagNames[id] }));

const schema = z.object({
  name: z.string().trim().min(1, 'Enter a name.').max(100, 'Use up to 100 characters.'),
  description: z.string().trim().max(500, 'Use up to 500 characters.'),
  price: priceSchema,
  taxCategoryId: z.string(),
  dietaryTags: z.array(z.enum(tags)),
  categoryIds: z.array(z.string()),
});

type Values = z.input<typeof schema>;

const serverFields = {
  name: 'name',
  description: 'description',
  basePrice: 'price',
  taxCategoryId: 'taxCategoryId',
} as const satisfies Record<string, keyof Values>;

function valuesOf(item: MenuItem | null, menu: Menu): Values {
  return {
    name: item?.name ?? '',
    description: item?.description ?? '',
    price: item ? majorUnits(item.basePrice.amount) : '',
    taxCategoryId: item?.taxCategoryId ?? menu.taxCategories[0]?.id ?? '',
    dietaryTags: item?.dietaryTags ?? [],
    categoryIds: item?.categoryIds ?? [],
  };
}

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
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(item, menu),
  });
  const { save, stale, reload } = useSave(form, serverFields, "Couldn't save the item. Try again.");
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async ({ price, description, categoryIds, ...values }) => {
    const body = {
      ...values,
      description: description || null,
      categoryIds: stillOnMenu(categoryIds, menu),
      basePrice: { amount: price, currency: menu.currency },
      modifierGroups: current?.modifierGroups ?? [],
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
  });

  function show(fresh: Menu) {
    const found = fresh.items.find(({ id }) => id === current?.id);
    if (found) {
      setCurrent(found);
      form.reset(valuesOf(found, fresh), { keepFieldsRef: true });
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
          onReload={() =>
            void reload(show, 'This item is no longer on the menu. Close this to see what is.')
          }
        />
      ) : null}
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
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
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : current ? 'Save item' : 'Add item'}
        </Button>
      </div>
    </form>
  );
}
