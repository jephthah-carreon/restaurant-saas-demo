import { Banner } from '@demo/ui/banner';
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
import {
  isMadeOfItems,
  mealsWith,
  menuQuery,
  tagNames,
  type Menu,
  type MenuItem,
  type MenuItemKind,
} from './menu-query';
import { FormProblem, StaleBanner } from '../../shared/use-save';
import { useWrite } from '../../shared/use-write';
import { useMenuSave } from './use-save';

const tagOptions = tags.map((id) => ({ id, name: tagNames[id] }));

/** Adds an item or a combo, or changes `item`. A shared demo restaurant's name and description are there to read. */
export function ItemForm({
  item,
  kind,
  menu,
  onSaved,
}: {
  item: MenuItem | null;
  kind: MenuItemKind;
  menu: Menu;
  onSaved: (saved: MenuItem) => Promise<void>;
}) {
  const isCombo = kind === 'combo';
  const thing = isCombo ? 'combo' : 'item';
  const [current, setCurrent] = useState(item);
  const form = useForm<ItemValues, unknown, ItemOutput>({
    resolver: zodResolver(itemSchema),
    defaultValues: itemValues(item, menu),
  });
  const { save, stale, reload } = useMenuSave(
    form,
    itemField,
    `Couldn't save the ${thing}. Try again.`,
  );
  const upload = useWrite();
  const { errors, isSubmitting } = form.formState;
  const meals = current && !isCombo ? mealsWith(current, menu) : [];

  const submit = form.handleSubmit(
    async ({ price, description, categoryIds, image, mealUpgradeComboId, ...values }) => {
      const body = {
        ...values,
        kind,
        description: description || null,
        categoryIds: stillOnMenu(categoryIds, menu),
        basePrice: { amount: price, currency: menu.currency },
        imageId: image?.id ?? null,
        presetImageKey: image?.presetKey ?? null,
        mealUpgradeComboId: mealUpgradeComboId || null,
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
      <Dialog.Title>
        {current ? `Edit ${current.name}` : `Add ${isCombo ? 'a combo' : 'an item'}`}
      </Dialog.Title>
      {stale ? (
        <StaleBanner
          thing={isCombo ? 'combo or one of its groups' : 'item, one of its groups or its meal'}
          isNew={!current}
          onReload={() =>
            void reload(
              menuQuery(),
              show,
              `This ${thing} is no longer on the menu. Close this to see what is.`,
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
        {isCombo ? (
          <Field.Hint>For the whole combo, before what its options add.</Field.Hint>
        ) : null}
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
      {meals.length > 0 ? (
        <Field.Root error={errors.mealUpgradeComboId?.message}>
          <Field.Label>Offer as a meal</Field.Label>
          <Field.Select {...form.register('mealUpgradeComboId')}>
            <option value="">No meal</option>
            {meals.map(({ id, name }) => (
              <option key={id} value={id}>
                {name}
              </option>
            ))}
          </Field.Select>
          <Field.Hint>
            Customers who add this item are asked if they want the meal instead.
          </Field.Hint>
          <Field.Error />
        </Field.Root>
      ) : null}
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
      {isCombo && !menu.modifierGroups.some(isMadeOfItems) ? (
        <Banner.Info>
          Make a modifier group of menu items first, on the Modifier groups page. A combo is made of
          such groups, for example one for the main and one for the drink.
        </Banner.Info>
      ) : null}
      {menu.modifierGroups.length > 0 || current?.modifierGroups.length ? (
        <ItemGroups form={form} menu={menu} isCombo={isCombo} />
      ) : null}
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale || upload.busy}>
          {isSubmitting ? 'Saving…' : `${current ? 'Save' : 'Add'} ${thing}`}
        </Button>
      </div>
    </form>
  );
}
