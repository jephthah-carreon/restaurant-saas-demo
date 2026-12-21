import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, redirect, useNavigate } from '@tanstack/react-router';
import { useState } from 'react';
import { sessionQuery } from '../shared/session';
import { signOut } from '../shared/sign-out';

export const Route = createFileRoute('/mfa-setup')({
  beforeLoad: async ({ context }) => {
    const session = await context.queryClient.ensureQueryData(sessionQuery());
    if (session.state !== 'mfa-setup') {
      throw redirect({ to: session.state === 'signed-in' ? '/' : '/sign-in' });
    }
  },
  component: MfaSetupPage,
});

function MfaSetupPage() {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [failed, setFailed] = useState(false);

  async function leave() {
    if (await signOut(queryClient)) {
      await navigate({ to: '/sign-in' });
    } else {
      setFailed(true);
    }
  }

  return (
    <AuthPage title="Set up a second step">
      {failed ? <Banner.Danger>Couldn't sign out. Try again.</Banner.Danger> : null}
      <p>
        This restaurant asks everyone for a second step when they sign in, and your account has none
        yet.
      </p>
      <Button variant="secondary" onClick={() => void leave()}>
        Sign out
      </Button>
    </AuthPage>
  );
}
