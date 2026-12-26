import { AuthPage } from '@demo/ui/auth-page';
import { createFileRoute, Link } from '@tanstack/react-router';
import { useState } from 'react';
import { Done } from '../features/account-links/done';
import { useLinkToken } from '../features/account-links/link-token';
import { PasswordForm } from '../features/account-links/password-form';
import { backoffice } from '../shared/api';

export const Route = createFileRoute('/reset-password')({ component: ResetPasswordPage });

function ResetPasswordPage() {
  const token = useLinkToken();
  const [done, setDone] = useState(false);

  if (done) {
    return (
      <AuthPage title="Your password is changed">
        <Done>Sign in with your new password.</Done>
      </AuthPage>
    );
  }

  return (
    <AuthPage title="Set a new password">
      {token === '' ? (
        <p>This link is incomplete. Open it from the email again, or ask for a new one.</p>
      ) : (
        <PasswordForm
          isNew
          action={{
            label: 'Set new password',
            busy: 'Saving…',
            fallback: "Couldn't set the password. Try again.",
          }}
          send={(newPassword) =>
            backoffice.POST('/api/auth/password-reset/confirm', { body: { token, newPassword } })
          }
          onDone={() => setDone(true)}
        />
      )}
      <Link to="/forgot-password" className="underline underline-offset-4">
        Ask for a new link
      </Link>
    </AuthPage>
  );
}
