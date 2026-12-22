import { AuthPage } from '@demo/ui/auth-page';
import { createFileRoute, redirect } from '@tanstack/react-router';
import { MfaSetup } from '../features/mfa-setup/mfa-setup';
import { platformSessionQuery } from '../shared/session';

interface MfaSetupSearch {
  next?: string;
}

export const Route = createFileRoute('/mfa-setup')({
  validateSearch: (search: Record<string, unknown>): MfaSetupSearch =>
    typeof search.next === 'string' ? { next: search.next } : {},
  beforeLoad: async ({ context }) => {
    const session = await context.queryClient.ensureQueryData(platformSessionQuery());
    if (!session) {
      throw redirect({ to: '/sign-in' });
    }

    if (!session.mfaSetupRequired) {
      throw redirect({ to: '/' });
    }
  },
  component: () => (
    <AuthPage title="Set up an authenticator app">
      <MfaSetupPage />
    </AuthPage>
  ),
});

function MfaSetupPage() {
  const { next } = Route.useSearch();
  return <MfaSetup next={next} />;
}
