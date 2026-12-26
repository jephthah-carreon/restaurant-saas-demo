import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { createFileRoute, Link } from '@tanstack/react-router';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { Done } from '../features/account-links/done';
import { backoffice } from '../shared/api';

const schema = z.object({ email: z.string().trim().pipe(z.email('Enter your email address.')) });

export const Route = createFileRoute('/forgot-password')({ component: ForgotPasswordPage });

function ForgotPasswordPage() {
  const [sent, setSent] = useState(false);
  const form = useForm({ resolver: zodResolver(schema), defaultValues: { email: '' } });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (values) => {
    const { error, response } = await backoffice.POST('/api/auth/password-reset', { body: values });
    if (response.ok) {
      setSent(true);
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't send the link. Try again."),
      });
    }
  });

  if (sent) {
    return (
      <AuthPage title="Check your email">
        <Done>
          If that address has an account at this restaurant, a link to set a new password is on its
          way. It works for 30 minutes.
        </Done>
      </AuthPage>
    );
  }

  return (
    <AuthPage title="Forgot your password?">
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
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Sending…' : 'Email me a link'}
        </Button>
      </form>
      <Link to="/sign-in" className="underline underline-offset-4">
        Back to sign in
      </Link>
    </AuthPage>
  );
}
