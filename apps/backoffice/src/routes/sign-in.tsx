import { safeNextPath } from '@demo/api-client/demo';
import { AuthPage } from '@demo/ui/auth-page';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, redirect, useNavigate } from '@tanstack/react-router';
import { useState } from 'react';
import { PasskeyButton } from '../features/sign-in/passkey-button';
import { PasswordStep, type PasswordOutcome } from '../features/sign-in/password-step';
import { SecondFactorStep } from '../features/sign-in/second-factor-step';
import { sessionQuery } from '../shared/session';

interface SignInSearch {
  next?: string;
}

export const Route = createFileRoute('/sign-in')({
  validateSearch: (search: Record<string, unknown>): SignInSearch =>
    typeof search.next === 'string' ? { next: search.next } : {},
  beforeLoad: async ({ context, search }) => {
    const session = await context.queryClient.ensureQueryData(sessionQuery());
    if (session.state === 'signed-in') {
      throw redirect({ href: safeNextPath(search.next, '/') });
    }
  },
  component: SignInPage,
});

function SignInPage() {
  const { next } = Route.useSearch();
  const [methods, setMethods] = useState<PasswordOutcome['methods']>();
  const [passkeyProblem, setPasskeyProblem] = useState<string>();
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  async function finish() {
    queryClient.clear();
    await navigate({ href: safeNextPath(next, '/') });
  }

  const clearPasskeyProblem = () => setPasskeyProblem(undefined);

  // Asking for a passkey ends a password sign-in that waits for its second step, so that starts over.
  function passkeyFailed(problem: string) {
    setPasskeyProblem(problem);
    setMethods(undefined);
  }

  return (
    <AuthPage title="Sign in to the back office">
      {passkeyProblem ? <Banner.Danger>{passkeyProblem}</Banner.Danger> : null}
      {methods ? (
        <>
          <SecondFactorStep methods={methods} onDone={() => void finish()} />
          <Button variant="ghost" onClick={() => setMethods(undefined)}>
            Start again
          </Button>
        </>
      ) : (
        <PasswordStep
          onStart={clearPasskeyProblem}
          onDone={(outcome) => {
            if (outcome.methods) {
              setMethods(outcome.methods);
            } else {
              void finish();
            }
          }}
        />
      )}
      <PasskeyButton
        onStart={clearPasskeyProblem}
        onDone={() => void finish()}
        onProblem={passkeyFailed}
      />
    </AuthPage>
  );
}
