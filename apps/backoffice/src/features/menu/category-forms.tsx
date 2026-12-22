import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { menuQuery, type Menu, type MenuCategory } from './menu-query';
import { FormProblem, StaleBanner } from '../../shared/use-save';
import { useMenuSave } from './use-save';

const schema = z.object({
  name: z.string().trim().min(1, 'Enter a name.').max(60, 'Use up to 60 characters.'),
});

const formField = (field: string) => (field === 'name' ? field : undefined);

/** Adds a category at the end of the menu. */
export function AddCategory({ onAdded }: { onAdded: (added: MenuCategory) => Promise<void> }) {
  const form = useForm<z.infer<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { name: '' },
  });
  const { save } = useMenuSave(form, formField, "Couldn't add the category. Try again.");
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (body) => {
    await save(
      () => backoffice.POST('/api/backoffice/menu/categories', { body }),
      async (added) => {
        form.reset();
        await onAdded(added);
      },
    );
  });

  return (
    <form
      noValidate
      aria-labelledby="add-category"
      onSubmit={(event) => void submit(event)}
      className="flex flex-col gap-4"
    >
      <h2 id="add-category" className="text-xl font-semibold">
        Add a category
      </h2>
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Category name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Hint>What customers see, such as Burgers.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Adding…' : 'Add category'}
        </Button>
      </div>
    </form>
  );
}

export function RenameCategory({
  category,
  onSaved,
}: {
  category: MenuCategory;
  onSaved: (saved: MenuCategory) => Promise<void>;
}) {
  const [current, setCurrent] = useState(category);
  const form = useForm<z.infer<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { name: category.name },
  });
  const { save, stale, reload } = useMenuSave(
    form,
    formField,
    "Couldn't rename the category. Try again.",
  );
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (body) => {
    await save(
      () =>
        backoffice.PUT('/api/backoffice/menu/categories/{categoryId}', {
          params: { path: { categoryId: current.id }, header: { 'If-Match': current.etag } },
          body,
        }),
      onSaved,
    );
  });

  function show(menu: Menu) {
    const found = menu.categories.find(({ id }) => id === current.id);
    if (found) {
      setCurrent(found);
      form.reset({ name: found.name }, { keepFieldsRef: true });
      form.setFocus('name');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>Rename {current.name}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="category"
          onReload={() =>
            void reload(
              menuQuery(),
              show,
              'This category is no longer on the menu. Close this to see what is.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.name?.message}>
        <Field.Label>Category name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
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
