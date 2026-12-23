import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import type { Tenant } from '../tenants/tenants-query';
import { AllowChangesDialog } from './allow-changes-dialog';
import { endSession } from './end-session';
import { reasonSchema } from './reason-schema';
import { supportSessionsQuery, type SupportSession } from './support-query';
import { SupportSessionList } from './support-session-list';
import { useSupportWrite } from './use-support-write';

/** The tenant's open support sessions, and starting one. Shown while its back office runs. */
export function TenantSupport({ tenant }: { tenant: Tenant }) {
  const session = useQuery(platformSessionQuery());
  if (tenant.status !== 'active' || !session.data || (session.data.isDemo && !tenant.isSeeded)) {
    return null;
  }

  return <SupportAccess tenant={tenant} />;
}

function SupportAccess({ tenant }: { tenant: Tenant }) {
  const sessions = useQuery(supportSessionsQuery());
  const { run, busy, message, announcement, status } = useSupportWrite();
  const [asking, setAsking] = useState(false);
  const form = useForm({
    resolver: zodResolver(reasonSchema(tenant.isSeeded)),
    defaultValues: { reason: '' },
  });
  const mine = sessions.data?.find((open) => open.isYours);

  const [blockedUrl, setBlockedUrl] = useState<string>();
  const [allowing, setAllowing] = useState<SupportSession>();

  const openBackOffice = async (id: string) => {
    // Opened in the click itself: a tab opened after the request may be blocked as a popup.
    const tab = window.open('', '_blank');
    setBlockedUrl(undefined);
    let url: string | undefined;
    const opened = await run(
      async () => {
        const result = await platform.POST('/api/platform/support-sessions/{id}/handoff', {
          params: { path: { id } },
        });
        url = result.data?.url;
        return result;
      },
      {
        done: `Opening the back office of ${tenant.name}.`,
        fallback: "Couldn't open the back office. Try again.",
      },
    );
    if (!opened || !url) {
      tab?.close();
    } else if (tab) {
      tab.opener = null;
      tab.location.href = url;
    } else {
      setBlockedUrl(url);
    }
  };

  const start = form.handleSubmit(async ({ reason }) => {
    setAsking(false);
    const started = await run(
      () =>
        platform.POST('/api/platform/support-sessions', { body: { tenantId: tenant.id, reason } }),
      {
        done: `Support session started in ${tenant.name}.`,
        fallback: "Couldn't start the session. Try again.",
      },
    );
    if (started) {
      form.reset();
    }
  });

  return (
    <section aria-labelledby="tenant-support" className="flex flex-col gap-4">
      <h2 id="tenant-support" className="text-xl font-semibold">
        Support access
      </h2>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {sessions.isPending ? (
        <p>Loading support sessions…</p>
      ) : sessions.data ? (
        <SupportSessionList
          sessions={sessions.data.filter((open) => open.tenantId === tenant.id)}
          busy={busy}
          onEnd={(open) => void endSession(run, open)}
          onAllow={setAllowing}
        />
      ) : (
        <Banner.Danger>
          The support sessions didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      )}
      {mine && mine.tenantId === tenant.id ? (
        <Button
          variant="secondary"
          disabled={busy}
          focusableWhenDisabled
          className="self-start"
          onClick={() => void openBackOffice(mine.id)}
        >
          Open back office
        </Button>
      ) : null}
      {blockedUrl ? (
        <p>
          Your browser blocked the new tab.{' '}
          <a href={blockedUrl} target="_blank" rel="noopener noreferrer" className="underline">
            Open the back office
          </a>{' '}
          within a minute.
        </p>
      ) : null}
      {mine && mine.tenantId !== tenant.id ? (
        <p>You have a session open in {mine.tenantName}. End it before you start one here.</p>
      ) : null}
      {mine ? null : (
        <Dialog.Root open={asking} onOpenChange={setAsking}>
          <Dialog.Trigger
            render={
              <Button
                variant="secondary"
                disabled={busy}
                focusableWhenDisabled
                className="self-start"
              />
            }
          >
            Start support session
          </Dialog.Trigger>
          <Dialog.Popup>
            <form
              noValidate
              onSubmit={(event) => void start(event)}
              className="flex flex-col gap-4"
            >
              <Dialog.Title>Start a support session in {tenant.name}?</Dialog.Title>
              <Dialog.Description>
                It lasts up to 60 minutes and ends after 15 minutes without use. The restaurant sees
                your name and the reason in its audit log.
              </Dialog.Description>
              <Field.Root error={form.formState.errors.reason?.message}>
                <Field.Label>Reason</Field.Label>
                <Field.Control type="text" autoComplete="off" {...form.register('reason')} />
                <Field.Hint>
                  Such as a ticket number and what you&rsquo;ll look at.
                  {tenant.isSeeded ? ' Other visitors can read it, so keep it short.' : ''}
                </Field.Hint>
                <Field.Error />
              </Field.Root>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button type="submit">Start session</Button>
              </div>
            </form>
          </Dialog.Popup>
        </Dialog.Root>
      )}
      <AllowChangesDialog session={allowing} run={run} onClose={() => setAllowing(undefined)} />
    </section>
  );
}
