import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { passkeysSupported } from '../../shared/passkey';

const schema = z.object({ value: z.string().trim().min(1, 'Enter the code.') });

const focusOnMount = (element: HTMLElement | null) => element?.focus();

/** The second sign-in step: a code from the authenticator app, or one of the recovery codes. */
export function SecondFactorStep({
  methods,
  onDone,
}: {
  methods: BackofficeSchemas['MfaMethod'][];
  onDone: () => void;
}) {
  const hasApp = methods.includes('authenticator');
  const hasRecovery = methods.includes('recoveryCode');
  const [recovery, setRecovery] = useState(!hasApp);
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { value: '' } });
  const { errors, isSubmitting } = form.formState;

  useEffect(() => form.setFocus('value'), [form]);

  const submit = form.handleSubmit(async ({ value }) => {
    const { data, error, response } = await backoffice.POST('/api/auth/sign-in/second-factor', {
      body: recovery ? { recoveryCode: value } : { code: value.replace(/\s/g, '') },
    });
    if (data) {
      onDone();
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't sign in. Try again."),
      });
    }
  });

  if (!hasApp && !hasRecovery) {
    return (
      <p ref={focusOnMount} tabIndex={-1} className="outline-none">
        Your account's second step is a passkey.{' '}
        {passkeysSupported()
          ? 'Use it to finish signing in.'
          : "This browser can't use passkeys, so sign in from one that can."}
      </p>
    );
  }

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
      <Button type="submit" disabled={isSubmitting}>
        {isSubmitting ? 'Checking…' : 'Continue'}
      </Button>
      {hasApp && hasRecovery ? (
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
      ) : null}
    </form>
  );
}
