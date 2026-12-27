import { PageTitle } from '@demo/ui/page-title';
import { isProblem, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { platform } from '../../shared/api';
import { platformSessionKey, platformSessionQuery } from '../../shared/session';
import { useStepUp } from '../../shared/step-up';
import { staffQuery, type StaffMember } from './staff-query';

type Action = 'sign-out' | 'suspend' | 'unsuspend';

const actionText: Record<Action, { button: string; confirm: string; done: string }> = {
  'sign-out': {
    button: 'End sessions',
    confirm:
      'Their admin sessions end within 5 minutes and any support session ends now. They can sign in again.',
    done: 'Sessions ended for',
  },
  suspend: {
    button: 'Suspend',
    confirm:
      'They can’t sign in until someone unsuspends them, their admin sessions end within 5 minutes and any support session ends now.',
    done: 'Suspended',
  },
  unsuspend: {
    button: 'Unsuspend',
    confirm: 'They can sign in again.',
    done: 'Unsuspended',
  },
};

export function StaffPage() {
  const staff = useQuery(staffQuery());

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div>
        <PageTitle>Platform staff · Admin</PageTitle>
        <h1 className="text-3xl font-semibold">Platform staff</h1>
        <p className="text-muted-foreground mt-1">Everyone who can sign in to the admin app.</p>
      </div>
      {staff.isPending ? (
        <p role="status">Loading staff…</p>
      ) : staff.data ? (
        <StaffList staff={staff.data} />
      ) : (
        <Banner.Danger>
          The staff list didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      )}
    </div>
  );
}

function StaffList({ staff }: { staff: StaffMember[] }) {
  const queryClient = useQueryClient();
  const session = useQuery(platformSessionQuery());
  const stepUp = useStepUp();
  const status = useRef<HTMLParagraphElement>(null);
  const [confirming, setConfirming] = useState<{ action: Action; person: StaffMember } | null>(
    null,
  );
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const canChange = session.data?.isDemo === false;

  async function run(action: Action, person: StaffMember) {
    setConfirming(null);
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      const options = { params: { path: { id: person.id } } };
      const { data, error, response } = await stepUp(
        {
          'sign-out': () => platform.POST('/api/platform/staff/{id}/sign-out', options),
          suspend: () => platform.POST('/api/platform/staff/{id}/suspend', options),
          unsuspend: () => platform.POST('/api/platform/staff/{id}/unsuspend', options),
        }[action],
      );
      if (data) {
        queryClient.setQueryData(staffQuery().queryKey, (current) =>
          current?.map((row) => (row.id === data.id ? data : row)),
        );
        setAnnouncement(`${actionText[action].done} ${person.displayName}.`);
        status.current?.focus();
      } else if (response.status === 401) {
        queryClient.setQueryData(platformSessionKey, null);
      } else if (!isProblem(error, 'auth.step_up_required')) {
        setMessage(problemMessage(response, error, "That didn't work. Try again."));
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col gap-4">
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <ul className="divide-border flex flex-col divide-y">
        {staff.map((person) => (
          <li key={person.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
            <div className="min-w-0">
              <p className="font-medium">
                {person.displayName}
                {person.isYou ? ' (you)' : ''}
              </p>
              <p className="text-muted-foreground text-sm break-words">
                {person.email}, {person.isSuspended ? 'suspended' : 'active'}, MFA{' '}
                {person.mfaEnabled ? 'on' : 'not set up'}
              </p>
            </div>
            {canChange && !person.isYou ? (
              <div className="flex flex-wrap gap-2">
                {(person.isSuspended
                  ? (['unsuspend'] as const)
                  : (['sign-out', 'suspend'] as const)
                ).map((action) => (
                  <Button
                    key={action}
                    variant="secondary"
                    disabled={busy}
                    focusableWhenDisabled
                    aria-label={`${actionText[action].button}: ${person.displayName}`}
                    onClick={() => setConfirming({ action, person })}
                  >
                    {actionText[action].button}
                  </Button>
                ))}
              </div>
            ) : null}
          </li>
        ))}
      </ul>
      <Dialog.Root open={confirming !== null} onOpenChange={(open) => !open && setConfirming(null)}>
        <Dialog.Popup>
          {confirming ? (
            <>
              <Dialog.Title>
                {actionText[confirming.action].button} for {confirming.person.displayName}?
              </Dialog.Title>
              <Dialog.Description>{actionText[confirming.action].confirm}</Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void run(confirming.action, confirming.person)}>
                  {actionText[confirming.action].button}
                </Button>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </div>
  );
}
