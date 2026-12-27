import { safeNextPath } from '@demo/api-client/demo';
import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { createFileRoute, redirect, useNavigate } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { AuthenticatorSetup } from '../features/mfa/authenticator-setup';
import { PasskeySetup } from '../features/mfa/passkey-setup';
import { RecoveryCodes } from '../features/mfa/recovery-codes';
import { sessionKey, sessionQuery } from '../shared/session';
import { signOut } from '../shared/sign-out';

interface MfaSetupSearch {
  next?: string;
}

export const Route = createFileRoute('/mfa-setup')({
  validateSearch: (search: Record<string, unknown>): MfaSetupSearch =>
    typeof search.next === 'string' ? { next: search.next } : {},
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
  const { next } = Route.useSearch();
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>();
  const [failed, setFailed] = useState(false);
  // Not refetched: the session is a full one while the recovery codes are still on screen.
  const { data: session } = useQuery({ ...sessionQuery(), enabled: false });
  const ended = session?.state === 'signed-out';

  useEffect(() => {
    if (ended) {
      void navigate({ to: '/sign-in' });
    }
  }, [ended, navigate]);

  async function finish() {
    queryClient.removeQueries({ queryKey: sessionKey });
    await navigate({ href: safeNextPath(next, '/') });
  }

  function added(codes: string[]) {
    if (codes.length > 0) {
      setRecoveryCodes(codes);
    } else {
      void finish();
    }
  }

  if (recoveryCodes) {
    return (
      <AuthPage title="Save your recovery codes">
        <RecoveryCodes codes={recoveryCodes} onSaved={() => void finish()} />
      </AuthPage>
    );
  }

  return (
    <AuthPage title="Set up a second step">
      {failed ? <Banner.Danger>Couldn't sign out. Try again.</Banner.Danger> : null}
      <p>
        This restaurant asks everyone for a second step when they sign in. Add one of these to carry
        on.
      </p>
      <AuthenticatorSetup onAdded={added} />
      <PasskeySetup onAdded={added} />
      <Button
        variant="ghost"
        onClick={() => void signOut(queryClient).then((ok) => setFailed(!ok))}
      >
        Sign out
      </Button>
    </AuthPage>
  );
}
