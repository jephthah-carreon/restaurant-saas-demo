import { safeNextPath } from '@demo/api-client/demo';
import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useNavigate } from '@tanstack/react-router';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { platformSessionKey } from '../../shared/session';

interface Secret {
  sharedKey: string;
  authenticatorUri: string;
}

const schema = z.object({ code: z.string().trim().min(1, 'Enter the code.') });

/** `next`: where the admin was going before sign-in sent them here. */
export function MfaSetup({ next }: { next?: string | undefined }) {
  const [secret, setSecret] = useState<Secret>();
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>();
  const [startError, setStartError] = useState<string>();
  const [starting, setStarting] = useState(false);
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { code: '' } });
  const { errors, isSubmitting } = form.formState;

  async function signInAgain() {
    queryClient.setQueryData(platformSessionKey, null);
    await navigate({ to: '/sign-in' });
  }

  async function start() {
    setStarting(true);
    setStartError(undefined);
    try {
      const { data, error, response } = await platform.POST(
        '/api/platform/auth/mfa/authenticator/setup',
      );
      if (data) {
        setSecret(data);
      } else if (response.status === 401) {
        await signInAgain();
      } else {
        setStartError(problemMessage(response, error, "Couldn't start the setup. Try again."));
      }
    } catch {
      setStartError(unreachableMessage);
    } finally {
      setStarting(false);
    }
  }

  const confirm = form.handleSubmit(async ({ code }) => {
    const { data, error, response } = await platform.POST(
      '/api/platform/auth/mfa/authenticator/confirm',
      {
        body: { code: code.replace(/\s/g, '') },
      },
    );
    if (data) {
      setRecoveryCodes(data.recoveryCodes);
    } else if (response.status === 401) {
      await signInAgain();
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "That code wasn't accepted."),
      });
    }
  });

  async function finish() {
    queryClient.removeQueries({ queryKey: platformSessionKey });
    await navigate({ href: safeNextPath(next, '/') });
  }

  if (recoveryCodes) {
    return (
      <div className="flex flex-col gap-4">
        <p>
          MFA is on. Save these recovery codes somewhere safe: each one signs you in once if you
          lose your phone. They won't be shown again.
        </p>
        <ul
          aria-label="Recovery codes"
          className="bg-muted grid grid-cols-2 gap-2 rounded-md p-4 font-mono text-sm"
        >
          {recoveryCodes.map((code) => (
            <li key={code}>{code}</li>
          ))}
        </ul>
        <Button onClick={() => void finish()}>Continue</Button>
      </div>
    );
  }

  if (!secret) {
    return (
      <div className="flex flex-col gap-4">
        <p>
          Platform staff need a second sign-in step. You'll need an authenticator app on your phone.
        </p>
        {startError ? <Banner.Danger>{startError}</Banner.Danger> : null}
        <Button onClick={() => void start()} disabled={starting}>
          {starting ? 'Starting…' : 'Start setup'}
        </Button>
      </div>
    );
  }

  return (
    <form
      noValidate
      onSubmit={(event) =>
        void confirm(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <p>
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
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <Field.Root error={errors.code?.message}>
        <Field.Label>Code from the app</Field.Label>
        <Field.Control
          autoComplete="one-time-code"
          inputMode="numeric"
          {...form.register('code')}
        />
        <Field.Error />
      </Field.Root>
      <Button type="submit" disabled={isSubmitting}>
        {isSubmitting ? 'Checking…' : 'Turn on MFA'}
      </Button>
    </form>
  );
}
