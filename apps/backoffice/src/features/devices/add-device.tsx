import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { sessionKey, signedOut } from '../../shared/session';
import { useSession } from '../../shared/session-provider';
import { nameSchema } from './device-settings';
import { devicesQuery, typeNames } from './devices-query';

const schema = z.object({
  storeId: z.string().min(1, 'Choose a store.'),
  type: z.enum(['pos', 'kiosk']),
  name: nameSchema,
});

const fields = ['storeId', 'type', 'name'] as const;

/** Adds a device to one of the stores you work in; it waits to pair until you get its code. */
export function AddDevice({ onAdded }: { onAdded: (text: string) => void }) {
  const queryClient = useQueryClient();
  const { me, storeId } = useSession();
  const stores = me.stores.open;
  const form = useForm<z.infer<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { storeId: storeId ?? stores[0]?.id ?? '', type: 'pos', name: '' },
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (values) => {
    const { data, error, response } = await backoffice.POST('/api/backoffice/devices', {
      body: values,
    });
    if (data) {
      form.resetField('name', { defaultValue: '' });
      await queryClient.invalidateQueries({ queryKey: devicesQuery().queryKey });
      onAdded(`${data.name} added. Pair it to start using it.`);
      return;
    }

    if (response.status === 401) {
      queryClient.setQueryData(sessionKey, signedOut);
      return;
    }

    const byField = fieldErrors(error);
    for (const field of fields) {
      if (byField[field]) {
        form.setError(field, { message: byField[field] });
      }
    }

    if (!fields.some((field) => byField[field])) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't add the device. Try again."),
      });
      void queryClient.invalidateQueries({ queryKey: devicesQuery().queryKey });
    }
  });

  return (
    <form
      noValidate
      aria-labelledby="add-device"
      onSubmit={(event) =>
        void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <h2 id="add-device" className="text-xl font-semibold">
        Add a device
      </h2>
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <Field.Root error={errors.storeId?.message}>
        <Field.Label>Device store</Field.Label>
        <Field.Select {...form.register('storeId')}>
          {stores.map((store) => (
            <option key={store.id} value={store.id}>
              {store.name}
            </option>
          ))}
        </Field.Select>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.type?.message}>
        <Field.Label>Type</Field.Label>
        <Field.Select {...form.register('type')}>
          {(['pos', 'kiosk'] as const).map((type) => (
            <option key={type} value={type}>
              {typeNames[type]}
            </option>
          ))}
        </Field.Select>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.name?.message}>
        <Field.Label>Device name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Hint>What staff call it, such as Front counter.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Adding…' : 'Add device'}
        </Button>
      </div>
    </form>
  );
}
