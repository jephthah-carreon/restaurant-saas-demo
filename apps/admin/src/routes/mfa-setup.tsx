import { createFileRoute, redirect } from '@tanstack/react-router';
import { MfaSetup } from '../features/mfa-setup/mfa-setup';
import { AuthPage } from '../shared/auth-page';
import { platformSessionQuery } from '../shared/session';

export const Route = createFileRoute('/mfa-setup')({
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
      <MfaSetup />
    </AuthPage>
  ),
});
