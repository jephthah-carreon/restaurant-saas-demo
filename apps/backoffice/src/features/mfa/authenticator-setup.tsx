import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { useMfaWrite } from './mfa-query';

const schema = z.object({
  code: z
    .string()
    .transform((code) => code.replace(/\s/g, ''))
    .pipe(z.string().regex(/^[0-9]{6}$/, 'Enter the 6 digits the app shows.')),
});

const focusOnMount = (element: HTMLElement | null) => element?.focus();

/** Adds an authenticator app: shows its key, then takes a code from it. `onRefused` runs after a refusal, which it also shows. */
export function AuthenticatorSetup({
  onAdded,
  onRefused,
}: {
  onAdded: (recoveryCodes: string[]) => void;
  onRefused?: () => void;
}) {
  const [secret, setSecret] = useState<BackofficeSchemas['AuthenticatorSetupResponse']>();
  const { run, busy, message } = useMfaWrite(onRefused);
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { code: '' } });

  async function start() {
    const started = await run(
      () => backoffice.POST('/api/auth/mfa/authenticator/setup'),
      "Couldn't start the setup. Try again.",
    );
    if (started?.data) {
      form.reset();
      setSecret(started.data);
    }
  }

  const confirm = form.handleSubmit(async (body) => {
    const confirmed = await run(
      () => backoffice.POST('/api/auth/mfa/authenticator/confirm', { body }),
      "That code wasn't accepted.",
    );
    if (confirmed?.data) {
      onAdded(confirmed.data.recoveryCodes);
    }
  });

  if (!secret) {
    return (
      <div className="flex flex-col gap-3">
        {message ? <Banner.Danger>{message}</Banner.Danger> : null}
        <Button
          variant="secondary"
          disabled={busy}
          focusableWhenDisabled
          onClick={() => void start()}
          className="self-start"
        >
          Set up an authenticator app
        </Button>
      </div>
    );
  }

  return (
    <form noValidate onSubmit={(event) => void confirm(event)} className="flex flex-col gap-4">
      <p ref={focusOnMount} tabIndex={-1} className="outline-none">
        Add this key to your authenticator app, or{' '}
        <a href={secret.authenticatorUri} className="underline">
          open it in the app
        </a>
        .
      </p>
      <dl className="flex flex-col gap-1">
        <dt className="text-sm font-medium">Setup key</dt>
        <dd className="bg-muted rounded-md p-3 font-mono text-sm break-all">{secret.sharedKey}</dd>
      </dl>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <Field.Root error={form.formState.errors.code?.message}>
        <Field.Label>Code from the app</Field.Label>
        <Field.Control
          autoComplete="one-time-code"
          inputMode="numeric"
          {...form.register('code')}
        />
        <Field.Error />
      </Field.Root>
      <div className="flex flex-wrap gap-3">
        <Button type="submit" disabled={busy} focusableWhenDisabled>
          Turn on the authenticator app
        </Button>
        <Button variant="ghost" disabled={busy} focusableWhenDisabled onClick={() => void start()}>
          Start again with a new key
        </Button>
      </div>
    </form>
  );
}
