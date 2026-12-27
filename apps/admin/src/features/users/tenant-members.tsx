import {
  fieldErrors,
  isProblem,
  problemMessage,
  unreachableMessage,
} from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { useStepUp } from '../../shared/step-up';
import { tenantPlanQuery } from '../tenants/plan-query';
import type { Tenant } from '../tenants/tenants-query';
import { membersQuery, type Member } from './users-query';

const statusNames: Record<Member['status'], string> = {
  active: 'Joined',
  invited: 'Invited',
  inviteExpired: 'Invite expired',
};

/** The tenant's people, with its Owners first; staff can invite, remove and hand over Owners where allowed. */
export function TenantMembers({ tenant }: { tenant: Tenant }) {
  const members = useQuery(membersQuery(tenant.id));
  const session = useQuery(platformSessionQuery());
  const canChange = session.data?.isDemo === false && !tenant.isSeeded && !tenant.isVisitors;

  return (
    <section aria-labelledby="tenant-members" className="flex flex-col gap-4">
      <h2 id="tenant-members" className="text-xl font-semibold">
        Members
      </h2>
      {members.isPending ? (
        <p role="status">Loading members…</p>
      ) : members.isError && members.data === undefined ? (
        <Banner.Danger>
          The member list didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      ) : (
        <MemberList tenant={tenant} members={members.data} canChange={canChange} />
      )}
      {canChange ? <InviteOwner tenant={tenant} /> : null}
    </section>
  );
}

type Pending = { kind: 'remove'; member: Member } | { kind: 'transfer'; member: Member };

function MemberList({
  tenant,
  members,
  canChange,
}: {
  tenant: Tenant;
  members: Member[];
  canChange: boolean;
}) {
  const queryClient = useQueryClient();
  const stepUp = useStepUp();
  const status = useRef<HTMLParagraphElement>(null);
  const [pending, setPending] = useState<Pending | null>(null);
  const [fromOwner, setFromOwner] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const owners = members.filter((member) => member.isOwner && member.status === 'active');

  async function act(work: () => Promise<string | null>) {
    setPending(null);
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      const done = await work();
      if (done) {
        void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
        await queryClient.invalidateQueries({ queryKey: membersQuery(tenant.id).queryKey });
        setAnnouncement(done);
        status.current?.focus();
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  const remove = (member: Member) =>
    act(async () => {
      const { error, response } = await platform.DELETE(
        '/api/platform/tenants/{tenantId}/owners/{membershipId}',
        { params: { path: { tenantId: tenant.id, membershipId: member.membershipId } } },
      );
      if (response.status === 204) {
        return member.status === 'active'
          ? `${member.displayName} is no longer an Owner.`
          : `${member.displayName}'s invite was withdrawn.`;
      }

      setMessage(problemMessage(response, error, "Couldn't remove the Owner. Try again."));
      return null;
    });

  const transfer = (member: Member, from: string) =>
    act(async () => {
      const { data, error, response } = await stepUp(() =>
        platform.POST('/api/platform/tenants/{tenantId}/ownership', {
          params: { path: { tenantId: tenant.id } },
          body: { fromMembershipId: from, toMembershipId: member.membershipId },
        }),
      );
      if (data) {
        queryClient.setQueryData(membersQuery(tenant.id).queryKey, data.members);
        return `${member.displayName} is now an Owner.`;
      }

      if (!isProblem(error, 'auth.step_up_required')) {
        setMessage(problemMessage(response, error, "Couldn't transfer ownership. Try again."));
      }

      return null;
    });

  return (
    <>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {members.length === 0 ? <p>No one has joined or been invited yet.</p> : null}
      <ul
        hidden={members.length === 0}
        aria-label="Members"
        className="divide-border flex flex-col divide-y rounded-md border"
      >
        {members.map((member) => (
          <li key={member.membershipId} className="flex flex-wrap items-center gap-3 p-3">
            <div className="min-w-48 flex-1">
              <p className="font-medium">
                {member.displayName}
                {member.isDemoPersona ? (
                  <span className="text-muted-foreground font-normal"> (demo account)</span>
                ) : null}
              </p>
              <p className="text-muted-foreground text-sm">
                {member.email ?? 'No email'} · {member.role} · {statusNames[member.status]}
                {member.isLocked ? ' · Locked' : ''}
              </p>
            </div>
            {canChange && member.isOwner ? (
              <Button
                variant="secondary"
                disabled={busy}
                focusableWhenDisabled
                onClick={() => setPending({ kind: 'remove', member })}
              >
                {member.status === 'active' ? 'Remove Owner' : 'Withdraw invite'}
              </Button>
            ) : null}
            {canChange && !member.isOwner && member.status === 'active' && owners.length > 0 ? (
              <Button
                variant="secondary"
                disabled={busy}
                focusableWhenDisabled
                onClick={() => {
                  setFromOwner(owners[0]!.membershipId);
                  setPending({ kind: 'transfer', member });
                }}
              >
                Make Owner
              </Button>
            ) : null}
          </li>
        ))}
      </ul>
      <Dialog.Root open={pending !== null} onOpenChange={(open) => !open && setPending(null)}>
        <Dialog.Popup>
          {pending?.kind === 'remove' ? (
            <>
              <Dialog.Title>
                {pending.member.status === 'active'
                  ? `Remove ${pending.member.displayName} as Owner?`
                  : `Withdraw ${pending.member.displayName}'s invite?`}
              </Dialog.Title>
              <Dialog.Description>
                {pending.member.status === 'active'
                  ? `They leave ${tenant.name} and are signed out of it. The restaurant keeps at least one Owner.`
                  : 'Their invite link stops working.'}
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void remove(pending.member)}>
                  {pending.member.status === 'active' ? 'Remove Owner' : 'Withdraw invite'}
                </Button>
              </div>
            </>
          ) : pending?.kind === 'transfer' ? (
            <>
              <Dialog.Title>Make {pending.member.displayName} an Owner?</Dialog.Title>
              <Dialog.Description>
                The Owner you choose becomes a Manager at the same time.
              </Dialog.Description>
              <Field.Root>
                <Field.Label>Owner who becomes a Manager</Field.Label>
                <Field.Select
                  value={fromOwner}
                  onChange={(event) => setFromOwner(event.target.value)}
                >
                  {owners.map((owner) => (
                    <option key={owner.membershipId} value={owner.membershipId}>
                      {owner.displayName}
                    </option>
                  ))}
                </Field.Select>
              </Field.Root>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void transfer(pending.member, fromOwner)}>
                  Transfer ownership
                </Button>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </>
  );
}

const inviteSchema = z.object({
  email: z.string().trim().email('Enter one email address.'),
  displayName: z.string().trim().min(1, 'Enter the name the team will see.').max(200),
});

type InviteValues = z.infer<typeof inviteSchema>;

function InviteOwner({ tenant }: { tenant: Tenant }) {
  const queryClient = useQueryClient();
  const [announcement, setAnnouncement] = useState('');
  const form = useForm<InviteValues>({
    resolver: zodResolver(inviteSchema),
    defaultValues: { email: '', displayName: '' },
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (values) => {
    setAnnouncement('');
    const { data, error, response } = await platform.POST(
      '/api/platform/tenants/{tenantId}/owners',
      {
        params: { path: { tenantId: tenant.id } },
        body: values,
      },
    );
    if (data) {
      form.reset();
      void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
      await queryClient.invalidateQueries({ queryKey: membersQuery(tenant.id).queryKey });
      setAnnouncement(`Invite sent to ${data.email ?? values.email}.`);
      return;
    }

    const byField = fieldErrors(error);
    for (const field of ['email', 'displayName'] as const) {
      const message = byField[field];
      if (message) {
        form.setError(field, { message });
      }
    }

    if (response.status === 409) {
      form.setError('email', {
        message: problemMessage(response, error, "This person can't be invited here."),
      });
    } else if (Object.keys(byField).length === 0) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't send the invite. Try again."),
      });
    }
  });

  return (
    <form
      noValidate
      aria-labelledby="invite-owner"
      onSubmit={(event) =>
        void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <h3 id="invite-owner" className="font-medium">
        Invite an Owner
      </h3>
      <p className="text-muted-foreground text-sm">
        They get an email with a link to {tenant.name}&rsquo;s own site, valid for 7 days. To
        replace an Owner, invite the new one, then remove the old one.
      </p>
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <p role="status">{announcement}</p>
      <Field.Root error={errors.email?.message}>
        <Field.Label>Owner's email</Field.Label>
        <Field.Control type="email" autoComplete="off" {...form.register('email')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.displayName?.message}>
        <Field.Label>Owner's name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('displayName')} />
        <Field.Error />
      </Field.Root>
      <div>
        <Button type="submit" disabled={isSubmitting} focusableWhenDisabled>
          {isSubmitting ? 'Sending…' : 'Send invite'}
        </Button>
      </div>
    </form>
  );
}
