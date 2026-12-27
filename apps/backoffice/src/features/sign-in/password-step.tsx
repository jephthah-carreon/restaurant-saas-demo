import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';

const schema = z.object({
  email: z.string().trim().min(1, 'Enter your email address.'),
  password: z.string().min(1, 'Enter your password.'),
});

/** Signed in, or the ways this account can give its second factor. */
export interface PasswordOutcome {
  methods?: BackofficeSchemas['MfaMethod'][];
}

export function PasswordStep({
  onStart,
  onDone,
}: {
  onStart: () => void;
  onDone: (outcome: PasswordOutcome) => void;
}) {
  const form = useForm({
    resolver: zodResolver(schema),
    defaultValues: { email: '', password: '' },
  });
  const { errors, isSubmitting } = form.formState;

  useEffect(() => form.setFocus('email'), [form]);

  const submit = form.handleSubmit(async (values) => {
    onStart();
    const { data, error, response } = await backoffice.POST('/api/auth/sign-in', {
      body: values,
    });
    if (data && 'methods' in data) {
      onDone({ methods: data.methods });
    } else if (data) {
      onDone({});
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
      <Field.Root error={errors.email?.message}>
        <Field.Label>Email</Field.Label>
        <Field.Control type="email" autoComplete="username" {...form.register('email')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.password?.message}>
        <Field.Label>Password</Field.Label>
        <Field.Control
          type="password"
          autoComplete="current-password"
          {...form.register('password')}
        />
        <Field.Error />
      </Field.Root>
      <Button type="submit" disabled={isSubmitting} focusableWhenDisabled>
        {isSubmitting ? 'Signing in…' : 'Sign in'}
      </Button>
    </form>
  );
}
