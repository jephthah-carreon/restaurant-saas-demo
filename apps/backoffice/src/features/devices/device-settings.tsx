import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { devicesQuery, type Device, type DeviceList } from './devices-query';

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

const formField = (field: string) => fields.find((name) => name === field);

/** A device's name, card reader and the setting its type uses: cash for a POS, the idle reset for a kiosk. */
export function DeviceSettings({
  device,
  onSaved,
}: {
  device: Device;
  onSaved: (saved: Device) => Promise<void>;
}) {
  const [current, setCurrent] = useState(device);
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(device),
  });
  const { errors, isSubmitting } = form.formState;
  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't save the device. Try again.",
    refreshes: devicesQuery().queryKey,
  });

  function show({ devices }: DeviceList) {
    const found = devices.find((row) => row.id === device.id);
    if (!found) {
      return false;
    }

    setCurrent(found);
    form.reset(valuesOf(found), { keepFieldsRef: true });
    form.setFocus('name');
    return true;
  }

  const submit = form.handleSubmit((values) =>
    save(
      () =>
        backoffice.PUT('/api/backoffice/devices/{deviceId}', {
          params: { path: { deviceId: current.id }, header: { 'If-Match': current.etag } },
          body: { ...values, readerId: values.readerId || null },
        }),
      onSaved,
    ),
  );

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>Settings for {current.name}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="device"
          onReload={() =>
            void reload(
              devicesQuery(),
              show,
              'This device is no longer in your stores. Close this and check the list.',
            )
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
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
