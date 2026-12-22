import { safeNextPath } from '@demo/api-client/demo';
import { AuthPage } from '@demo/ui/auth-page';
import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, redirect, useNavigate } from '@tanstack/react-router';
import { useState } from 'react';
import { PasswordStep, type PasswordOutcome } from '../features/sign-in/password-step';
import { SecondFactorStep } from '../features/sign-in/second-factor-step';
import { platformSessionQuery } from '../shared/session';

interface SignInSearch {
  next?: string;
}

export const Route = createFileRoute('/sign-in')({
  validateSearch: (search: Record<string, unknown>): SignInSearch =>
    typeof search.next === 'string' ? { next: search.next } : {},
  beforeLoad: async ({ context, search }) => {
    const session = await context.queryClient.ensureQueryData(platformSessionQuery());
    if (session && !session.mfaSetupRequired) {
      throw redirect({ href: safeNextPath(search.next, '/') });
    }
  },
  component: SignInPage,
});

function SignInPage() {
  const { next } = Route.useSearch();
  const [step, setStep] = useState<'password' | 'second-factor'>('password');
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  async function finish(outcome: PasswordOutcome | 'signed-in') {
    if (outcome === 'second-factor') {
      setStep('second-factor');
      return;
    }

    queryClient.clear();
    if (outcome === 'set-up-mfa') {
      await navigate({ to: '/mfa-setup', search: next ? { next } : {} });
    } else {
      await navigate({ href: safeNextPath(next, '/') });
    }
  }

  return (
    <AuthPage title="Sign in to the admin app">
      {step === 'password' ? (
        <PasswordStep onDone={(outcome) => void finish(outcome)} />
      ) : (
        <>
          <SecondFactorStep onDone={() => void finish('signed-in')} />
          <Button variant="ghost" onClick={() => setStep('password')}>
            Start again
          </Button>
        </>
      )}
    </AuthPage>
  );
}
