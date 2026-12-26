import { safeNextPath } from '@demo/api-client/demo';
import { AuthPage } from '@demo/ui/auth-page';
import { useQueryClient } from '@tanstack/react-query';
import { createFileRoute, Link, redirect, useNavigate } from '@tanstack/react-router';
import { SignInSteps } from '../features/sign-in/sign-in-steps';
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
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  async function finish() {
    queryClient.clear();
    await navigate({ href: safeNextPath(next, '/') });
  }

  return (
    <AuthPage title="Sign in to the back office">
      <SignInSteps onSignedIn={() => void finish()} />
      <Link to="/forgot-password" className="underline underline-offset-4">
        Forgot your password?
      </Link>
    </AuthPage>
  );
}
