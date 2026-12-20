import { fieldErrors, isProblem } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useMemo, useRef, useState } from 'react';
import { useForm, type UseFormRegisterReturn } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { problemMessage, unreachableMessage } from '../../shared/problem-message';
import { platformSessionQuery } from '../../shared/session';
import { tenantPlanQuery } from './plan-query';
import { storesQuery, type Store } from './stores-query';
import { TimeZoneField, timeZoneSchema } from './tenant-fields';
import { marketNames, type Market } from './tenant-labels';
import { tenantQuery, type Tenant } from './tenants-query';

/** The tenant's stores; staff can add, change and deactivate them where allowed. */
export function TenantStores({ tenant }: { tenant: Tenant }) {
  const stores = useQuery(storesQuery(tenant.id));
  const session = useQuery(platformSessionQuery());
  const canChange = session.data?.isDemo === false && !tenant.isSeeded;

  return (
    <section aria-labelledby="tenant-stores" className="flex flex-col gap-4">
      <h2 id="tenant-stores" className="text-xl font-semibold">
        Stores
      </h2>
      {stores.isError && stores.data ? (
        <Banner.Warning>
          This list may be out of date. Refresh the page to see the latest.
        </Banner.Warning>
      ) : null}
      {stores.data ? (
        <StoreList tenant={tenant} stores={stores.data} canChange={canChange} />
      ) : stores.isError ? (
        <Banner.Danger>
          The store list didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      ) : (
        <p role="status">Loading stores…</p>
      )}
      {canChange ? <AddStore tenant={tenant} /> : null}
    </section>
  );
}

type Open = { kind: 'edit' | 'deactivate'; store: Store };

function StoreList({
  tenant,
  stores,
  canChange,
}: {
  tenant: Tenant;
  stores: Store[];
  canChange: boolean;
}) {
  const queryClient = useQueryClient();
  const status = useRef<HTMLParagraphElement>(null);
  const [open, setOpen] = useState<Open | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  async function saved(done: string) {
    setOpen(null);
    void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
    await queryClient.invalidateQueries({ queryKey: storesQuery(tenant.id).queryKey });
    setAnnouncement(done);
    status.current?.focus();
  }

  async function reload(opened: Open) {
    const fresh = await queryClient.fetchQuery({ ...storesQuery(tenant.id), staleTime: 0 });
    const store = fresh.find((row) => row.id === opened.store.id);
    setOpen((now) => (now !== opened ? now : store ? { kind: 'edit', store } : null));
    return store;
  }

  async function setActive(store: Store, active: boolean) {
    setOpen(null);
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      const options = { params: { path: { tenantId: tenant.id, storeId: store.id } } };
      const { data, error, response } = active
        ? await platform.POST(
            '/api/platform/tenants/{tenantId}/stores/{storeId}/reactivate',
            options,
          )
        : await platform.POST(
            '/api/platform/tenants/{tenantId}/stores/{storeId}/deactivate',
            options,
          );
      if (data) {
        await saved(active ? `${store.name} is active again.` : `${store.name} is inactive.`);
      } else {
        setMessage(
          problemMessage(
            response,
            error,
            `Couldn't ${active ? 'reactivate' : 'deactivate'} the store. Try again.`,
          ),
        );
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {stores.length === 0 ? <p>No stores yet.</p> : null}
      <ul
        hidden={stores.length === 0}
        aria-label="Stores"
        className="divide-border flex flex-col divide-y rounded-md border"
      >
        {stores.map((store) => (
          <li key={store.id} className="flex flex-wrap items-center gap-3 p-3">
            <div className="min-w-48 flex-1">
              <p className="font-medium">{store.name}</p>
              <p className="text-muted-foreground text-sm">
                /{store.slug}, {store.timeZone}, {marketNames[store.taxMarket]} tax,{' '}
                {store.status === 'active' ? 'active' : 'inactive'}
              </p>
            </div>
            {canChange ? (
              <>
                <Button
                  variant="secondary"
                  aria-label={`Edit ${store.name}`}
                  disabled={busy}
                  onClick={() => setOpen({ kind: 'edit', store })}
                >
                  Edit
                </Button>
                <Button
                  variant="secondary"
                  aria-label={`${store.status === 'active' ? 'Deactivate' : 'Reactivate'} ${store.name}`}
                  disabled={busy}
                  onClick={() =>
                    store.status === 'active'
                      ? setOpen({ kind: 'deactivate', store })
                      : void setActive(store, true)
                  }
                >
                  {store.status === 'active' ? 'Deactivate' : 'Reactivate'}
                </Button>
              </>
            ) : null}
          </li>
        ))}
      </ul>
      <Dialog.Root open={open !== null} onOpenChange={(next) => !next && setOpen(null)}>
        <Dialog.Popup>
          {open?.kind === 'edit' ? (
            <EditStore
              tenantId={tenant.id}
              store={open.store}
              onSaved={saved}
              onReload={() => reload(open)}
            />
          ) : open ? (
            <>
              <Dialog.Title>Deactivate {open.store.name}?</Dialog.Title>
              <Dialog.Description>
                It stops taking orders. Its data stays, and you can reactivate it later.
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void setActive(open.store, false)}>Deactivate store</Button>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </>
  );
}

const editSchema = z.object({ timeZone: timeZoneSchema, taxMarket: z.enum(['us', 'au']) });

function EditStore({
  tenantId,
  store,
  onSaved,
  onReload,
}: {
  tenantId: string;
  store: Store;
  onSaved: (done: string) => Promise<void>;
  onReload: () => Promise<Store | undefined>;
}) {
  const [stale, setStale] = useState(false);
  const form = useForm<z.infer<typeof editSchema>>({
    resolver: zodResolver(editSchema),
    defaultValues: { timeZone: store.timeZone, taxMarket: store.taxMarket },
  });
  const { errors, isSubmitting } = form.formState;

  async function reload() {
    form.clearErrors('root');
    const fresh = await onReload();
    if (fresh) {
      form.reset({ timeZone: fresh.timeZone, taxMarket: fresh.taxMarket }, { keepFieldsRef: true });
      setStale(false);
      form.setFocus('timeZone');
    }
  }

  const submit = form.handleSubmit(async (values) => {
    const { data, error, response } = await platform.PUT(
      '/api/platform/tenants/{tenantId}/stores/{storeId}',
      {
        params: { path: { tenantId, storeId: store.id }, header: { 'If-Match': store.etag } },
        body: values,
      },
    );
    if (data) {
      await onSaved(`${store.name} saved.`);
      return;
    }

    if (response.status === 412) {
      setStale(true);
      return;
    }

    const byField = fieldErrors(error);
    for (const field of ['timeZone', 'taxMarket'] as const) {
      if (byField[field]) {
        form.setError(field, { message: byField[field] });
      }
    }

    if (Object.keys(byField).length === 0) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't save the store. Try again."),
      });
    }
  });

  return (
    <form
      noValidate
      onSubmit={(event) =>
        void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <Dialog.Title>Edit {store.name}</Dialog.Title>
      {stale ? (
        <Banner.Warning>
          <span>
            Someone changed this store since you opened it. Reload to see their change, then make
            yours again.
          </span>{' '}
          <Button
            variant="secondary"
            onClick={() =>
              void reload().catch(() => form.setError('root', { message: unreachableMessage }))
            }
          >
            Reload
          </Button>
        </Banner.Warning>
      ) : null}
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <TimeZoneField
        label="Store time zone"
        error={errors.timeZone?.message}
        {...form.register('timeZone')}
      />
      <TaxMarketField error={errors.taxMarket?.message} {...form.register('taxMarket')} />
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : 'Save store'}
        </Button>
      </div>
    </form>
  );
}

function TaxMarketField({
  error,
  ...control
}: UseFormRegisterReturn & { error: string | undefined }) {
  return (
    <Field.Root error={error}>
      <Field.Label>Store tax market</Field.Label>
      <Field.Select {...control}>
        {(Object.keys(marketNames) as Market[]).map((key) => (
          <option key={key} value={key}>
            {marketNames[key]}
          </option>
        ))}
      </Field.Select>
      <Field.Error />
    </Field.Root>
  );
}

const addSchema = editSchema.extend({
  name: z.string().trim().min(1, 'Enter the store’s name.').max(200, 'Use up to 200 characters.'),
  slug: z
    .string()
    .trim()
    .regex(/^[a-z0-9-]{3,63}$/, 'Use 3 to 63 lower-case letters, digits and hyphens.'),
});

function AddStore({ tenant }: { tenant: Tenant }) {
  const queryClient = useQueryClient();
  const [announcement, setAnnouncement] = useState('');
  const values = useMemo(
    () => ({ name: '', slug: '', timeZone: tenant.timeZone, taxMarket: tenant.market }),
    [tenant.timeZone, tenant.market],
  );
  const form = useForm<z.infer<typeof addSchema>>({
    resolver: zodResolver(addSchema),
    values,
    resetOptions: { keepDirtyValues: true },
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (values) => {
    setAnnouncement('');
    const { data, error, response } = await platform.POST(
      '/api/platform/tenants/{tenantId}/stores',
      { params: { path: { tenantId: tenant.id } }, body: values },
    );
    if (data) {
      form.reset(undefined, { keepDirtyValues: false });
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: storesQuery(tenant.id).queryKey }),
        queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey }),
        queryClient.invalidateQueries({ queryKey: tenantQuery(tenant.id).queryKey, exact: true }),
        queryClient.invalidateQueries({ queryKey: ['platform', 'tenants'], exact: true }),
      ]);
      setAnnouncement(`${data.name} added.`);
      return;
    }

    const byField = fieldErrors(error);
    for (const field of ['name', 'slug', 'timeZone', 'taxMarket'] as const) {
      if (byField[field]) {
        form.setError(field, { message: byField[field] });
      }
    }

    if (isProblem(error, 'store.slug_taken')) {
      form.setError('slug', {
        message: problemMessage(response, error, 'Another store has this slug.'),
      });
    } else if (Object.keys(byField).length === 0) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't add the store. Try again."),
      });
    }
  });

  return (
    <form
      noValidate
      aria-labelledby="add-store"
      onSubmit={(event) =>
        void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
      }
      className="flex flex-col gap-4"
    >
      <h3 id="add-store" className="font-medium">
        Add a store
      </h3>
      {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
      <p role="status">{announcement}</p>
      <Field.Root error={errors.name?.message}>
        <Field.Label>Store name</Field.Label>
        <Field.Control autoComplete="off" {...form.register('name')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.slug?.message}>
        <Field.Label>Store slug</Field.Label>
        <Field.Control autoComplete="off" {...form.register('slug')} />
        <Field.Hint>
          The store&rsquo;s path on the tenant&rsquo;s site. It can&rsquo;t change later.
        </Field.Hint>
        <Field.Error />
      </Field.Root>
      <TimeZoneField
        label="Store time zone"
        error={errors.timeZone?.message}
        {...form.register('timeZone')}
      />
      <TaxMarketField error={errors.taxMarket?.message} {...form.register('taxMarket')} />
      <div>
        <Button type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Adding…' : 'Add store'}
        </Button>
      </div>
    </form>
  );
}
