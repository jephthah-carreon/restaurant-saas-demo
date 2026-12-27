import { Button } from '@demo/ui/button';
import { Can } from '@demo/ui/permissions';
import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import {
  createFileRoute,
  Link,
  Outlet,
  useNavigate,
  useRouter,
  type LinkProps,
} from '@tanstack/react-router';
import { useEffect, useRef, useState } from 'react';
import { Breadcrumbs } from '../features/shell/breadcrumbs';
import { PersonaBanner } from '../features/shell/persona-banner';
import { SupportBanner } from '../features/support/support-banner';
import { NoticesNavItem } from '../features/notices/notices-nav-item';
import { StoreSwitcher } from '../features/shell/store-switcher';
import { SessionEndedError } from '../shared/api';
import { requireSession, sessionKey, sessionQuery, signedOut, type Me } from '../shared/session';
import { SessionProvider } from '../shared/session-provider';
import { signOut } from '../shared/sign-out';
import { useLiveSession } from '../shared/use-live-session';

export const Route = createFileRoute('/_app')({
  beforeLoad: requireSession,
  component: AppLayout,
});

function AppLayout() {
  const { data: session } = useSuspenseQuery(sessionQuery());
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const router = useRouter();

  useEffect(() => {
    if (session.state === 'signed-out') {
      void navigate({ to: '/sign-in', search: { next: router.state.location.href } });
    } else if (session.state === 'mfa-setup') {
      void navigate({ to: '/mfa-setup', search: { next: router.state.location.href } });
    }
  }, [session, navigate, router]);

  // Another member signed in from another tab: the shell starts over for them, and the page's own check has to as well.
  const member = session.state === 'signed-in' ? session.me.membershipId : undefined;
  const checkedFor = useRef(member);
  useEffect(() => {
    if (member && member !== checkedFor.current) {
      checkedFor.current = member;
      void router.invalidate();
    }
  }, [member, router]);

  useEffect(
    () =>
      queryClient.getQueryCache().subscribe((event) => {
        if (
          event.type === 'updated' &&
          event.action.type === 'error' &&
          event.action.error instanceof SessionEndedError
        ) {
          queryClient.setQueryData(sessionKey, signedOut);
        }
      }),
    [queryClient],
  );

  return session.state === 'signed-in' ? (
    <Shell key={session.me.membershipId} me={session.me} />
  ) : null;
}

function Shell({ me }: { me: Me }) {
  useLiveSession(me.version);

  return (
    <SessionProvider me={me}>
      <div className="flex min-h-dvh flex-wrap font-sans">
        <nav
          aria-label="Back office"
          className="flex w-full flex-col gap-6 bg-zinc-900 p-4 text-zinc-100 print:hidden md:min-h-dvh md:w-60"
        >
          <p className="px-2 text-lg font-semibold">{me.restaurant}</p>
          <StoreSwitcher />
          <ul className="flex flex-col gap-1">
            <NavItem to="/">Home</NavItem>
            {/* A support visit isn't a staff account: its own password, MFA and sessions are the admin's. */}
            {me.support ? null : <NavItem to="/account">Your account</NavItem>}
            <Can permission="reports.read">
              <NavItem to="/reports">Reports</NavItem>
            </Can>
            <Can permission="performance.run">
              <NavItem to="/performance">Performance</NavItem>
            </Can>
            <Can permission="orders.read">
              <NavItem to="/orders">Orders</NavItem>
            </Can>
            <Can permission="customers.read">
              <NavItem to="/customers">Customers</NavItem>
            </Can>
            <Can permission="menus.read">
              <NavItem to="/menu">Menu</NavItem>
            </Can>
            <Can permission="discounts.manage">
              <NavItem to="/promo-codes">Promo codes</NavItem>
            </Can>
            <Can permission="stores.read">
              <NavItem to="/hours">Opening hours</NavItem>
              <NavItem to="/ordering">Ordering</NavItem>
              <NavItem to="/tables">Tables</NavItem>
            </Can>
            <NavItem to="/settings/security">Security</NavItem>
            <Can permission="settings.read">
              <NavItem to="/settings/payments">Payments</NavItem>
              <NavItem to="/settings/taxes">Taxes</NavItem>
              <NavItem to="/settings/customer-details">Customer details</NavItem>
            </Can>
            {me.features.includes('devices') ? (
              <Can permission="devices.manage">
                <NavItem to="/devices">Devices</NavItem>
              </Can>
            ) : null}
            {me.stores.allStores ? (
              <Can permission="audit.read">
                <NavItem to="/audit">Audit log</NavItem>
                <NoticesNavItem />
              </Can>
            ) : null}
          </ul>
          <div className="mt-auto flex flex-col gap-2 border-t border-zinc-700 px-2 pt-4 text-sm">
            <p className="font-medium">{me.displayName}</p>
            <p className="text-zinc-300">{me.role.name}</p>
            <SignOutButton />
          </div>
        </nav>
        <main className="flex min-w-0 flex-[999_1_560px] flex-col gap-6 p-6 md:p-10">
          <div className="contents print:hidden">
            <SupportBanner />
            <PersonaBanner />
            <Breadcrumbs />
          </div>
          <Outlet />
        </main>
      </div>
    </SessionProvider>
  );
}

function NavItem({ to, children }: { to: LinkProps['to']; children: string }) {
  return (
    <li>
      <Link
        to={to}
        activeOptions={{ exact: to === '/' }}
        className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
      >
        {children}
      </Link>
    </li>
  );
}

function SignOutButton() {
  const queryClient = useQueryClient();
  const [failed, setFailed] = useState(false);

  return (
    <>
      <Button
        variant="secondary"
        onClick={() => void signOut(queryClient).then((done) => setFailed(!done))}
        className="self-start"
      >
        Sign out
      </Button>
      {failed ? (
        <p role="alert" className="text-red-300">
          Couldn't sign out. Try again.
        </p>
      ) : null}
    </>
  );
}
