import { Button } from '@demo/ui/button';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { Link, Outlet, createFileRoute, useNavigate, useRouter } from '@tanstack/react-router';
import { useEffect, useState } from 'react';
import { platform, SessionEndedError } from '../shared/api';
import { platformSessionKey, platformSessionQuery, requireStaff } from '../shared/session';
import { StepUpProvider } from '../shared/step-up';

export const Route = createFileRoute('/_staff')({
  beforeLoad: requireStaff,
  component: StaffLayout,
});

const timeFormat = new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' });

function StaffLayout() {
  const { data: session } = useSuspenseQuery(platformSessionQuery());
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const router = useRouter();
  const [signOutFailed, setSignOutFailed] = useState(false);

  useEffect(() => {
    if (session === null) {
      void navigate({ to: '/sign-in', search: { next: router.state.location.href } });
    }
  }, [session, navigate, router]);

  useEffect(
    () =>
      queryClient.getQueryCache().subscribe((event) => {
        if (
          event.type === 'updated' &&
          event.action.type === 'error' &&
          event.action.error instanceof SessionEndedError
        ) {
          queryClient.setQueryData(platformSessionKey, null);
        }
      }),
    [queryClient],
  );

  async function signOut() {
    setSignOutFailed(false);
    try {
      const { response } = await platform.POST('/api/platform/auth/sign-out');
      if (!response.ok && response.status !== 401) {
        setSignOutFailed(true);
        return;
      }
    } catch {
      setSignOutFailed(true);
      return;
    }

    queryClient.removeQueries({
      predicate: (query) => query.queryKey.join('/') !== platformSessionKey.join('/'),
    });
    queryClient.setQueryData(platformSessionKey, null);
  }

  return (
    <div className="flex min-h-dvh flex-wrap font-sans">
      <nav
        aria-label="Admin"
        className="flex w-full flex-col gap-6 bg-zinc-900 p-4 text-zinc-100 md:min-h-dvh md:w-60"
      >
        <p className="px-2 text-lg font-semibold">Admin</p>
        <ul className="flex flex-col gap-1">
          <li>
            <Link
              to="/"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Tenants
            </Link>
          </li>
          <li>
            <Link
              to="/users"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Users
            </Link>
          </li>
          <li>
            <Link
              to="/staff"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Platform staff
            </Link>
          </li>
          <li>
            <Link
              to="/support"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Support sessions
            </Link>
          </li>
          <li>
            <Link
              to="/audit"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Audit log
            </Link>
          </li>
          <li>
            <Link
              to="/health"
              className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
            >
              Health
            </Link>
          </li>
        </ul>
        <div className="mt-auto flex flex-col gap-2 border-t border-zinc-700 px-2 pt-4 text-sm">
          <p className="font-medium">{session?.displayName}</p>
          {session ? (
            <p className="text-zinc-300">
              Session ends {timeFormat.format(new Date(session.expiresAt))}
            </p>
          ) : null}
          <Button variant="secondary" onClick={() => void signOut()} className="self-start">
            Sign out
          </Button>
          {signOutFailed ? (
            <p role="alert" className="text-red-300">
              Couldn't sign out. Try again.
            </p>
          ) : null}
        </div>
      </nav>
      <main className="min-w-0 flex-[999_1_560px] p-6 md:p-10">
        <StepUpProvider>
          <Outlet />
        </StepUpProvider>
      </main>
    </div>
  );
}
