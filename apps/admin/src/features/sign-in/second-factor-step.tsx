import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';

const appCode = z
  .string()
  .transform((code) => code.replace(/\s/g, ''))
  .pipe(z.string().regex(/^[0-9]{6}$/, 'Enter the 6 digits the app shows.'));

const recoveryCode = z
  .string()
  .trim()
  .min(1, 'Enter the code.')
  .max(32, 'Enter one of your recovery codes.');

/** The second sign-in step: a code from the authenticator app, or one of the recovery codes. */
export function SecondFactorStep({ onDone }: { onDone: () => void }) {
  const [recovery, setRecovery] = useState(false);
  const form = useForm({
    resolver: zodResolver(z.object({ value: recovery ? recoveryCode : appCode })),
    defaultValues: { value: '' },
  });
  const { errors, isSubmitting } = form.formState;

  useEffect(() => form.setFocus('value'), [form]);

  const submit = form.handleSubmit(async ({ value }) => {
    const { data, error, response } = await platform.POST(
      '/api/platform/auth/sign-in/second-factor',
      {
        body: recovery ? { recoveryCode: value } : { code: value },
      },
    );
    if (data) {
      onDone();
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't sign in. Try again."),
      });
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
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <Field.Root error={errors.value?.message}>
        <Field.Label>{recovery ? 'Recovery code' : 'Code from your authenticator app'}</Field.Label>
        <Field.Control
          autoComplete="one-time-code"
          inputMode={recovery ? 'text' : 'numeric'}
          {...form.register('value')}
        />
        <Field.Error />
      </Field.Root>
      <Button type="submit" disabled={isSubmitting} focusableWhenDisabled>
        {isSubmitting ? 'Checking…' : 'Continue'}
      </Button>
      <Button
        variant="ghost"
        onClick={() => {
          setRecovery(!recovery);
          form.setValue('value', '');
          form.clearErrors();
        }}
      >
        {recovery ? 'Use the authenticator app' : 'Use a recovery code'}
      </Button>
    </form>
  );
}
