import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';
import { Done } from '../features/account-links/done';
import { useLinkToken } from '../features/account-links/link-token';
import { PasswordForm } from '../features/account-links/password-form';
import { backoffice } from '../shared/api';
import { sessionQuery } from '../shared/session';
import { signOut } from '../shared/sign-out';

export const Route = createFileRoute('/accept-invite')({ component: AcceptInvitePage });

function AcceptInvitePage() {
  const token = useLinkToken();
  const queryClient = useQueryClient();
  const [joinedToken, setJoinedToken] = useState('');
  const joined = token !== '' && joinedToken === token;
  const session = useQuery({ ...sessionQuery(), enabled: token !== '' && !joined });
  const signedInAs = session.data?.state === 'signed-in' ? session.data.me.displayName : undefined;
  const hasSession = session.data !== undefined && session.data.state !== 'signed-out';
  const [signOutFailed, setSignOutFailed] = useState(false);
  const invite = useQuery({
    queryKey: ['invite', token],
    queryFn: async () => {
      const { data, error, response } = await backoffice.POST('/api/auth/invites/lookup', {
        body: { token },
      });
      return data
        ? { data }
        : { problem: problemMessage(response, error, "Couldn't open the invite. Try again.") };
    },
    enabled: token !== '' && !session.isPending && !hasSession,
    retry: false,
    staleTime: Infinity,
    gcTime: 0,
  });

  if (joined) {
    return (
      <AuthPage title="You've joined">
        <Done>Sign in with your email and password to open the back office.</Done>
      </AuthPage>
    );
  }

  if (token === '') {
    return (
      <AuthPage title="Accept your invite">
        <p>This link is incomplete. Open it from the email again.</p>
      </AuthPage>
    );
  }

  if (hasSession) {
    return (
      <AuthPage title="Accept your invite">
        {signOutFailed ? <Banner.Danger>Couldn't sign out. Try again.</Banner.Danger> : null}
        <p>
          {signedInAs === undefined ? "You're signed in" : `You're signed in as ${signedInAs}`}.
          Sign out to accept this invite.
        </p>
        <Button onClick={() => void signOut(queryClient).then((ok) => setSignOutFailed(!ok))}>
          Sign out
        </Button>
      </AuthPage>
    );
  }

  const problem = invite.isError ? unreachableMessage : invite.data?.problem;
  if (problem !== undefined) {
    return (
      <AuthPage title="Accept your invite">
        <Banner.Danger>{problem}</Banner.Danger>
        <Button variant="secondary" onClick={() => void invite.refetch()}>
          Try again
        </Button>
      </AuthPage>
    );
  }

  const found = invite.data?.data;
  if (found === undefined) {
    return (
      <AuthPage title="Accept your invite">
        <p role="status">Opening your invite…</p>
      </AuthPage>
    );
  }

  return (
    <AuthPage title="Accept your invite">
      <p>
        {found.accountExists
          ? `Hi ${found.displayName}. You already have an account, so enter its password to join.`
          : `Hi ${found.displayName}. Choose a password to join.`}
      </p>
      <PasswordForm
        key={token}
        email={found.email}
        isNew={!found.accountExists}
        action={{
          label: 'Join',
          busy: 'Joining…',
          fallback: "Couldn't accept the invite. Try again.",
        }}
        send={(password) =>
          backoffice.POST('/api/auth/invites/accept', { body: { token, password } })
        }
        onDone={() => setJoinedToken(token)}
      />
    </AuthPage>
  );
}
