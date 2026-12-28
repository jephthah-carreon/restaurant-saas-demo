import { PageTitle } from '@demo/ui/page-title';
import {
  fieldErrors,
  isProblem,
  problemMessage,
  unreachableMessage,
} from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { useMemo, useRef, useState } from 'react';
import { FormProvider, useForm } from 'react-hook-form';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { useStepUp } from '../../shared/step-up';
import { TenantSupport } from '../support/tenant-support';
import { TenantMembers } from '../users/tenant-members';
import { TenantFields, tenantFieldsSchema, type TenantFieldValues } from './tenant-fields';
import { statusNames } from './tenant-labels';
import { tenantPaymentsQuery } from './payments-query';
import { tenantPlanQuery } from './plan-query';
import { storesQuery } from './stores-query';
import { TenantDevices } from './tenant-devices';
import { TenantPayments } from './tenant-payments';
import { TenantPlan } from './tenant-plan';
import { TenantStores } from './tenant-stores';
import { tenantQuery, type Tenant } from './tenants-query';

export function TenantDetail({ tenantId }: { tenantId: string }) {
  const tenant = useQuery(tenantQuery(tenantId));
  const session = useQuery(platformSessionQuery());
  const [reloads, setReloads] = useState(0);
  const [ownVersion, setOwnVersion] = useState<string | null>(null);

  if (tenant.isPending) {
    return (
      <>
        <PageTitle>Tenant · Admin</PageTitle>
        <p role="status">Loading the tenant…</p>
      </>
    );
  }

  if (tenant.isError && tenant.data === undefined) {
    return (
      <>
        <PageTitle>Tenant · Admin</PageTitle>
        <Banner.Danger>The tenant didn't load. Refresh the page to try again.</Banner.Danger>
      </>
    );
  }

  if (tenant.data === null) {
    return (
      <div className="flex max-w-xl flex-col gap-4">
        <PageTitle>Tenant not found · Admin</PageTitle>
        <h1 className="text-3xl font-semibold">Tenant not found</h1>
        <p>No tenant has this address. It may have been deleted.</p>
        <Link to="/" className="underline underline-offset-4">
          Back to tenants
        </Link>
      </div>
    );
  }

  const data = tenant.data;
  const ownDatabase = data.storeCount === null;
  const lookOnly = !canDemoChange(data) && session.data?.isDemo !== false;
  const primaryHost = data.hosts.find((host) => host.isPrimary)?.host;
  return (
    <div className="flex max-w-xl flex-col gap-8">
      <div>
        <Link to="/" className="text-muted-foreground text-sm underline-offset-4 hover:underline">
          Tenants
        </Link>
        <PageTitle>{`${data.name} · Admin`}</PageTitle>
        <h1 className="mt-1 text-3xl font-semibold">{data.name}</h1>
        <dl className="text-muted-foreground mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          <dt>Status</dt>
          <dd>{statusNames[data.status]}</dd>
          <dt>Host</dt>
          <dd>{primaryHost ?? 'None'}</dd>
          {ownDatabase ? null : (
            <>
              <dt>Stores</dt>
              <dd>{data.storeCount}</dd>
            </>
          )}
        </dl>
      </div>
      {data.isSeeded ? (
        <Banner.Info>
          This is one of the demo&rsquo;s shared restaurants: it can&rsquo;t be suspended or
          deleted, or change market or currency.
        </Banner.Info>
      ) : null}
      {lookOnly && session.data ? (
        <Banner.Info>Demo admins can look at this restaurant but not change it.</Banner.Info>
      ) : null}
      {ownDatabase ? (
        <Banner.Info>
          This restaurant&rsquo;s data is in a database of its own, which this app can&rsquo;t open.
        </Banner.Info>
      ) : (
        <>
          {lookOnly ? null : (
            <EditTenant
              key={`${data.id}:${reloads}`}
              tenant={data}
              ownVersion={ownVersion}
              onReloaded={() => setReloads((count) => count + 1)}
            />
          )}
          <TenantPlan tenant={data} onChanged={setOwnVersion} />
          <TenantStores tenant={data} />
          <TenantDevices tenant={data} />
          <TenantPayments tenant={data} />
          <TenantMembers tenant={data} />
          <TenantSupport tenant={data} />
        </>
      )}
      {lookOnly ? null : <TenantActions tenant={data} onChanged={setOwnVersion} />}
    </div>
  );
}

/** A demo admin may change the shared restaurants and their own, not one that staff made. */
function canDemoChange(tenant: Tenant): boolean {
  return tenant.isSeeded || tenant.isVisitors;
}

const staleText =
  'Someone changed this tenant since you opened it. Reload to see their change, then make yours again.';

function sameFields(left: Tenant, right: Tenant): boolean {
  const a = valuesOf(left);
  const b = valuesOf(right);
  return (
    a.name === b.name &&
    a.market === b.market &&
    a.currency === b.currency &&
    a.timeZone === b.timeZone
  );
}

function valuesOf(tenant: Tenant): TenantFieldValues {
  return {
    name: tenant.name,
    market: tenant.market,
    currency: tenant.currency,
    timeZone: tenant.timeZone,
  };
}

interface EditTenantProps {
  tenant: Tenant;
  ownVersion: string | null;
  onReloaded: () => void;
}

function EditTenant({ tenant, ownVersion, onReloaded }: EditTenantProps) {
  const queryClient = useQueryClient();
  const [refused, setRefused] = useState(false);
  const [base, setBase] = useState(tenant);
  const [announcement, setAnnouncement] = useState('');
  const values = useMemo(() => valuesOf(tenant), [tenant]);
  const form = useForm<TenantFieldValues>({
    resolver: zodResolver(tenantFieldsSchema),
    values,
    resetOptions: { keepDirtyValues: true, keepDirty: true },
  });
  const { errors, isSubmitting, isDirty } = form.formState;

  const ownChangeOnly = tenant.etag === ownVersion && sameFields(tenant, base);
  if (tenant.etag !== base.etag && (!isDirty || ownChangeOnly)) {
    setBase(tenant);
  }

  const stale = refused || tenant.etag !== base.etag;

  async function reload() {
    await queryClient.fetchQuery({ ...tenantQuery(tenant.id), staleTime: 0 });
    onReloaded();
  }

  const submit = form.handleSubmit(async (values) => {
    setAnnouncement('');
    await queryClient.cancelQueries({ queryKey: tenantQuery(tenant.id).queryKey });
    const body = tenant.isSeeded
      ? { ...values, market: tenant.market, currency: tenant.currency }
      : values;
    const { data, error, response } = await platform.PUT('/api/platform/tenants/{id}', {
      params: { path: { id: tenant.id }, header: { 'If-Match': base.etag } },
      body,
    });
    // The stores can have moved to another tax market even when the tenant wasn't saved.
    void queryClient.invalidateQueries({ queryKey: storesQuery(tenant.id).queryKey });
    if (data) {
      setBase(data);
      form.reset(valuesOf(data));
      queryClient.setQueryData(tenantQuery(tenant.id).queryKey, data);
      await queryClient.invalidateQueries({ queryKey: ['platform', 'tenants'], exact: true });
      void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
      void queryClient.invalidateQueries({ queryKey: tenantPaymentsQuery(tenant.id).queryKey });
      setAnnouncement('Saved.');
      return;
    }

    if (response.status === 412) {
      setRefused(true);
      return;
    }

    const byField = fieldErrors(error);
    for (const field of ['name', 'market', 'currency', 'timeZone'] as const) {
      const message = byField[field];
      if (message) {
        form.setError(field, { message });
      }
    }

    if (Object.keys(byField).length === 0) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't save the tenant. Try again."),
      });
    }
  });

  return (
    <section aria-labelledby="edit-tenant" className="flex flex-col gap-4">
      <h2 id="edit-tenant" className="text-xl font-semibold">
        Details
      </h2>
      <form
        noValidate
        onSubmit={(event) =>
          void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
        }
        className="flex flex-col gap-4"
      >
        {stale ? (
          <Banner.QuietWarning>
            <span>{staleText}</span>{' '}
            <Button
              variant="secondary"
              onClick={() =>
                void reload().catch(() => form.setError('root', { message: unreachableMessage }))
              }
            >
              Reload
            </Button>
          </Banner.QuietWarning>
        ) : null}
        {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
        <p role="status">
          {announcement}
          {stale ? <span className="sr-only">{staleText}</span> : null}
        </p>
        <FormProvider {...form}>
          <TenantFields marketLocked={tenant.isSeeded} />
        </FormProvider>
        <div>
          <Button type="submit" disabled={isSubmitting || stale} focusableWhenDisabled>
            {isSubmitting ? 'Saving…' : 'Save changes'}
          </Button>
        </div>
      </form>
    </section>
  );
}

type Action = 'suspend' | 'reactivate' | 'delete';

const runningLabels: Record<Action, string> = {
  suspend: 'Suspending…',
  reactivate: 'Reactivating…',
  delete: 'Deleting…',
};

function TenantActions({
  tenant,
  onChanged,
}: {
  tenant: Tenant;
  onChanged: (version: string) => void;
}) {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const stepUp = useStepUp();
  const session = useQuery(platformSessionQuery());
  const heading = useRef<HTMLHeadingElement>(null);
  const [confirming, setConfirming] = useState<'suspend' | 'delete' | null>(null);
  const [running, setRunning] = useState<Action | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  async function changed(updated: Tenant, done: string) {
    await queryClient.cancelQueries({ queryKey: tenantQuery(tenant.id).queryKey });
    onChanged(updated.etag);
    queryClient.setQueryData(tenantQuery(tenant.id).queryKey, updated);
    await queryClient.invalidateQueries({ queryKey: ['platform', 'tenants'], exact: true });
    void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
    setAnnouncement(done);
    heading.current?.focus();
  }

  async function run(action: Action, work: () => Promise<void>) {
    setConfirming(null);
    setRunning(action);
    setMessage(null);
    setAnnouncement('');
    try {
      await work();
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setRunning(null);
    }
  }

  const suspend = () =>
    run('suspend', async () => {
      const { data, error, response } = await stepUp(() =>
        platform.POST('/api/platform/tenants/{id}/suspend', {
          params: { path: { id: tenant.id } },
        }),
      );
      if (data) {
        await changed(data, 'Tenant suspended.');
      } else if (!isProblem(error, 'auth.step_up_required')) {
        setMessage(problemMessage(response, error, "Couldn't suspend the tenant. Try again."));
      }
    });

  const reactivate = () =>
    run('reactivate', async () => {
      const { data, error, response } = await platform.POST(
        '/api/platform/tenants/{id}/reactivate',
        {
          params: { path: { id: tenant.id } },
        },
      );
      if (data) {
        await changed(data, 'Tenant reactivated.');
      } else {
        setMessage(problemMessage(response, error, "Couldn't reactivate the tenant. Try again."));
      }
    });

  const remove = () =>
    run('delete', async () => {
      const { error, response } = await stepUp(() =>
        platform.DELETE('/api/platform/tenants/{id}', {
          params: { path: { id: tenant.id }, header: { 'If-Match': tenant.etag } },
        }),
      );
      if (response.status === 204) {
        queryClient.removeQueries({ queryKey: tenantQuery(tenant.id).queryKey });
        await queryClient.invalidateQueries({ queryKey: ['platform', 'tenants'], exact: true });
        await navigate({ to: '/' });
      } else if (response.status === 412) {
        await queryClient.invalidateQueries({ queryKey: tenantQuery(tenant.id).queryKey });
        setMessage(
          'Someone changed this tenant since you opened it, so it wasn’t deleted. The page now shows their change; delete it again if you still want to.',
        );
      } else if (!isProblem(error, 'auth.step_up_required')) {
        setMessage(problemMessage(response, error, "Couldn't delete the tenant. Try again."));
      }
    });

  // Staff stop a visitor's restaurant, so its visitor can't start it again.
  const staffOnly = tenant.isVisitors && session.data?.isDemo !== false;
  const canSuspend = tenant.status === 'active' && !tenant.isSeeded && !staffOnly;
  const canReactivate = tenant.status === 'suspended' && !staffOnly;
  const canDelete = !tenant.isSeeded;
  if (!canSuspend && !canReactivate && !canDelete) {
    return null;
  }

  const busy = running !== null;
  return (
    <section aria-labelledby="tenant-status" className="flex flex-col gap-4">
      <h2
        id="tenant-status"
        ref={heading}
        tabIndex={-1}
        className="text-xl font-semibold outline-none"
      >
        Status
      </h2>
      <p role="status">{announcement}</p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <div className="flex flex-wrap gap-3">
        {canSuspend ? (
          <Button
            variant="secondary"
            disabled={busy}
            focusableWhenDisabled
            onClick={() => setConfirming('suspend')}
          >
            {running === 'suspend' ? runningLabels.suspend : 'Suspend tenant'}
          </Button>
        ) : null}
        {canReactivate ? (
          <Button
            variant="secondary"
            disabled={busy}
            focusableWhenDisabled
            onClick={() => void reactivate()}
          >
            {running === 'reactivate' ? runningLabels.reactivate : 'Reactivate tenant'}
          </Button>
        ) : null}
        {canDelete ? (
          <Button
            variant="secondary"
            disabled={busy}
            focusableWhenDisabled
            onClick={() => setConfirming('delete')}
          >
            {running === 'delete' ? runningLabels.delete : 'Delete tenant'}
          </Button>
        ) : null}
      </div>
      <Dialog.Root open={confirming !== null} onOpenChange={(open) => !open && setConfirming(null)}>
        <Dialog.Popup>
          {confirming === 'suspend' ? (
            <>
              <Dialog.Title>Suspend {tenant.name}?</Dialog.Title>
              <Dialog.Description>
                Its storefront and back office stop working, and everyone in it is signed out,
                support sessions included. You can reactivate it later.
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void suspend()}>Suspend tenant</Button>
              </div>
            </>
          ) : (
            <>
              <Dialog.Title>Delete {tenant.name}?</Dialog.Title>
              <Dialog.Description>
                {tenant.isVisitors
                  ? 'It is cleared away for good, with its orders, menu and history.'
                  : `It leaves the tenant list, its hosts stop working and everyone signed in is signed out. Its slug, ${tenant.slug}, can’t be used again.`}
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void remove()}>Delete tenant</Button>
              </div>
            </>
          )}
        </Dialog.Popup>
      </Dialog.Root>
    </section>
  );
}
