import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { sessionKey, signedOut } from '../../shared/session';
import { devicesQuery, type Device } from './devices-query';

export const nameSchema = z
  .string()
  .trim()
  .min(1, 'Enter a name.')
  .max(100, 'Use up to 100 characters.');

const schema = z.object({
  name: nameSchema,
  allowCash: z.boolean(),
  idleResetSeconds: z.coerce
    .number<string>()
    .int('Enter whole seconds.')
    .min(15, 'Enter between 15 and 600 seconds.')
    .max(600, 'Enter between 15 and 600 seconds.'),
  readerId: z
    .string()
    .trim()
    .regex(
      /^[A-Za-z0-9_]{0,64}$/,
      "Enter the reader's id: up to 64 letters, digits and underscores.",
    ),
});

type Values = z.input<typeof schema>;
const fields = ['name', 'allowCash', 'idleResetSeconds', 'readerId'] as const;

function valuesOf(device: Device): Values {
  return {
    name: device.name,
    allowCash: device.allowCash,
    idleResetSeconds: String(device.idleResetSeconds),
    readerId: device.readerId ?? '',
  };
}

/** Focuses the element once, when it mounts: a stable ref, so later renders leave focus where the user put it. */
const focusOnMount = (node: HTMLElement | null) => node?.focus();

/** A device's name, card reader and the setting its type uses: cash for a POS, the idle reset for a kiosk. */
export function DeviceSettings({
  device,
  onSaved,
}: {
  device: Device;
  onSaved: (saved: Device) => Promise<void>;
}) {
  const queryClient = useQueryClient();
  const [current, setCurrent] = useState(device);
  const [stale, setStale] = useState(false);
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(device),
  });
  const { errors, isSubmitting } = form.formState;

  async function reload() {
    form.clearErrors('root');
    const fresh = await queryClient.fetchQuery({ ...devicesQuery(), staleTime: 0 });
    const found = fresh.devices.find((row) => row.id === device.id);
    if (found) {
      setCurrent(found);
      form.reset(valuesOf(found), { keepFieldsRef: true });
      setStale(false);
      form.setFocus('name');
    } else {
      setStale(false);
      form.setError('root', {
        message: 'This device is no longer in your stores. Close this and check the list.',
      });
    }
  }

  const submit = form.handleSubmit(async (values) => {
    const { data, error, response } = await backoffice.PUT('/api/backoffice/devices/{deviceId}', {
      params: { path: { deviceId: current.id }, header: { 'If-Match': current.etag } },
      body: { ...values, readerId: values.readerId || null },
    });
    if (data) {
      await onSaved(data);
      return;
    }

    if (response.status === 401) {
      queryClient.setQueryData(sessionKey, signedOut);
      return;
    }

    if (response.status === 412) {
      setStale(true);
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
        message: problemMessage(response, error, "Couldn't save the device. Try again."),
      });
      void queryClient.invalidateQueries({ queryKey: devicesQuery().queryKey });
    }
  });

  return (
    <form
      noValidate
      onSubmit={(event) =>
        void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <Dialog.Title>Settings for {current.name}</Dialog.Title>
      {stale ? (
        <Banner.Warning>
          <span>
            Someone changed this device since you opened it. Reload to see their change, then make
            yours again.
          </span>{' '}
          <Button
            variant="secondary"
            ref={focusOnMount}
            onClick={() =>
              void reload().catch(() => form.setError('root', { message: unreachableMessage }))
            }
          >
            Reload
          </Button>
        </Banner.Warning>
      ) : null}
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <Field.Root error={errors.name?.message}>
        <Field.Label>Device name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Error />
      </Field.Root>
      {device.type === 'pos' ? (
        <label className="flex items-center gap-3">
          <input type="checkbox" className="size-5" {...form.register('allowCash')} />
          Takes cash
        </label>
      ) : (
        <Field.Root error={errors.idleResetSeconds?.message}>
          <Field.Label>Start over after (seconds)</Field.Label>
          <Field.Control inputMode="numeric" {...form.register('idleResetSeconds')} />
          <Field.Hint>How long the kiosk waits without a touch, from 15 to 600 seconds.</Field.Hint>
          <Field.Error />
        </Field.Root>
      )}
      <Field.Root error={errors.readerId?.message}>
        <Field.Label>Card reader id</Field.Label>
        <Field.Control autoComplete="off" {...form.register('readerId')} />
        <Field.Hint>Leave it empty when no card reader is linked.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save device'}
        </Button>
      </div>
    </form>
  );
}
