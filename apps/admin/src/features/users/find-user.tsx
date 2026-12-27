import { PageTitle } from '@demo/ui/page-title';
import { isProblem, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { useRef, useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { useStepUp } from '../../shared/step-up';
import { userQuery, type UserAccount } from './users-query';

const schema = z.object({ email: z.string().trim().min(1, "Enter the account's email address.") });

interface FindUserProps {
  email: string | undefined;
  onSearch: (email: string) => void;
}

export function FindUser({ email, onSearch }: FindUserProps) {
  const form = useForm<z.infer<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { email: email ?? '' },
  });
  const queryClient = useQueryClient();
  const submit = form.handleSubmit((values) =>
    values.email === email
      ? queryClient.invalidateQueries({ queryKey: userQuery(values.email).queryKey })
      : onSearch(values.email),
  );

  return (
    <div className="flex max-w-xl flex-col gap-6">
      <div>
        <PageTitle>Users · Admin</PageTitle>
        <h1 className="text-3xl font-semibold">Users</h1>
        <p className="text-muted-foreground mt-1">
          Find a person by their whole email address to see where they belong.
        </p>
      </div>
      <form
        noValidate
        role="search"
        onSubmit={(event) => void submit(event)}
        className="flex flex-wrap items-end gap-3"
      >
        <div className="min-w-64 flex-1">
          <Field.Root error={form.formState.errors.email?.message}>
            <Field.Label>Email</Field.Label>
            <Field.Control type="email" autoComplete="off" {...form.register('email')} />
            <Field.Error />
          </Field.Root>
        </div>
        <Button type="submit">Find</Button>
      </form>
      {email ? <Account email={email} /> : null}
    </div>
  );
}

function Account({ email }: { email: string }) {
  const account = useQuery(userQuery(email));

  if (account.isPending) {
    return <p role="status">Looking up {email}…</p>;
  }

  if (account.isError && account.data === undefined) {
    return <Banner.Danger>The lookup didn't finish. Try again.</Banner.Danger>;
  }

  if (account.data === null) {
    return <p role="status">No account has the email {email}.</p>;
  }

  return <AccountCard account={account.data} />;
}

function AccountCard({ account }: { account: UserAccount }) {
  return (
    <section aria-labelledby="account" className="flex flex-col gap-4">
      <div>
        <h2 id="account" className="text-xl font-semibold">
          {account.email}
        </h2>
        <dl className="text-muted-foreground mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          <dt>Sign-in</dt>
          <dd>{account.isLocked ? 'Locked' : 'Allowed'}</dd>
          <dt>MFA</dt>
          <dd>{account.mfaEnabled ? 'On' : 'Off'}</dd>
        </dl>
      </div>
      {account.isDemoPersona ? (
        <Banner.Info>
          This is a shared demo account, so it can&rsquo;t be locked, have its MFA reset or be
          signed out.
        </Banner.Info>
      ) : null}
      <div>
        <h3 className="font-medium">Memberships</h3>
        {account.memberships.length === 0 ? (
          <p className="text-muted-foreground text-sm">Not a member of any tenant.</p>
        ) : (
          <ul className="mt-2 flex flex-col gap-1">
            {account.memberships.map((membership) => (
              <li key={membership.membershipId}>
                <Link
                  to="/tenants/$tenantId"
                  params={{ tenantId: membership.tenantId }}
                  className="font-medium underline-offset-4 hover:underline"
                >
                  {membership.tenantName}
                </Link>{' '}
                <span className="text-muted-foreground text-sm">
                  as {membership.displayName}, {membership.role}
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>
      {account.isDemoPersona ? null : <AccountActions account={account} />}
    </section>
  );
}

type Action = 'lock' | 'unlock' | 'reset-mfa' | 'sign-out';

const actionText: Record<
  Action,
  { button: string; running: string; done: string; failed: string }
> = {
  lock: {
    button: 'Lock account',
    running: 'Locking…',
    done: 'Account locked.',
    failed: "Couldn't lock the account. Try again.",
  },
  unlock: {
    button: 'Unlock account',
    running: 'Unlocking…',
    done: 'Account unlocked.',
    failed: "Couldn't unlock the account. Try again.",
  },
  'reset-mfa': {
    button: 'Reset MFA',
    running: 'Resetting…',
    done: 'MFA reset.',
    failed: "Couldn't reset MFA. Try again.",
  },
  'sign-out': {
    button: 'Sign out everywhere',
    running: 'Signing out…',
    done: 'Signed out everywhere.',
    failed: "Couldn't sign the account out. Try again.",
  },
};

const confirmText: Record<Action, string> = {
  lock: 'They can’t sign in to any restaurant until unlocked, and every session they have ends.',
  unlock: 'They can sign in again.',
  'reset-mfa':
    'Their authenticator app, passkeys and recovery codes are removed and every session ends. Until they set MFA up again, their password alone signs them in, unless the restaurant requires MFA.',
  'sign-out': 'Every session they have, in every restaurant, ends.',
};

function AccountActions({ account }: { account: UserAccount }) {
  const queryClient = useQueryClient();
  const session = useQuery(platformSessionQuery());
  const stepUp = useStepUp();
  const heading = useRef<HTMLHeadingElement>(null);
  const [confirming, setConfirming] = useState<Action | null>(null);
  const [running, setRunning] = useState<Action | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  if (session.data?.isDemo !== false) {
    return null;
  }

  async function run(action: Action) {
    setConfirming(null);
    setRunning(action);
    setMessage(null);
    setAnnouncement('');
    try {
      const options = { params: { path: { id: account.id } } };
      const send = {
        lock: () => platform.POST('/api/platform/users/{id}/lock', options),
        unlock: () => platform.POST('/api/platform/users/{id}/unlock', options),
        'reset-mfa': () => platform.POST('/api/platform/users/{id}/reset-mfa', options),
        'sign-out': () => platform.POST('/api/platform/users/{id}/sign-out', options),
      }[action];
      const { data, error, response } =
        action === 'reset-mfa' || action === 'sign-out' ? await stepUp(send) : await send();
      if (data) {
        queryClient.setQueryData(userQuery(account.email).queryKey, data);
        setAnnouncement(actionText[action].done);
        heading.current?.focus();
      } else if (!isProblem(error, 'auth.step_up_required')) {
        setMessage(problemMessage(response, error, actionText[action].failed));
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setRunning(null);
    }
  }

  const actions: Action[] = [account.isLocked ? 'unlock' : 'lock', 'reset-mfa', 'sign-out'];
  return (
    <div className="flex flex-col gap-3">
      <h3 ref={heading} tabIndex={-1} className="font-medium outline-none">
        Access
      </h3>
      <p role="status">{announcement}</p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <div className="flex flex-wrap gap-3">
        {actions.map((action) => (
          <Button
            key={action}
            variant="secondary"
            disabled={running !== null}
            focusableWhenDisabled
            onClick={() => setConfirming(action)}
          >
            {running === action ? actionText[action].running : actionText[action].button}
          </Button>
        ))}
      </div>
      <Dialog.Root open={confirming !== null} onOpenChange={(open) => !open && setConfirming(null)}>
        <Dialog.Popup>
          {confirming ? (
            <>
              <Dialog.Title>
                {actionText[confirming].button} for {account.email}?
              </Dialog.Title>
              <Dialog.Description>{confirmText[confirming]}</Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void run(confirming)}>
                  {actionText[confirming].button}
                </Button>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </div>
  );
}
