import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState, type FormEvent } from 'react';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { plansQuery, tenantPlanQuery, type Plan, type TenantPlan as PlanData } from './plan-query';
import { tenantQuery, type Tenant } from './tenants-query';

const featureNames: Record<string, string> = {
  devices: 'Devices',
  'promo-codes': 'Promo codes',
  delivery: 'Delivery',
};

interface TenantPlanProps {
  tenant: Tenant;
  onChanged: (version: string) => void;
}

/** The tenant's plan with its use against the limits, and its feature switches. */
export function TenantPlan({ tenant, onChanged }: TenantPlanProps) {
  const plan = useQuery(tenantPlanQuery(tenant.id));
  const plans = useQuery(plansQuery());

  return (
    <section aria-labelledby="tenant-plan" className="flex flex-col gap-4">
      <h2 id="tenant-plan" className="text-xl font-semibold">
        Plan and features
      </h2>
      {plan.data && plans.data ? (
        <>
          {plan.isError ? (
            <Banner.Warning>
              This plan may be out of date. Refresh the page to see the latest.
            </Banner.Warning>
          ) : null}
          <Usage plan={plan.data} />
          <PlanForm tenant={tenant} plan={plan.data} plans={plans.data} onChanged={onChanged} />
        </>
      ) : plan.isError || plans.isError ? (
        <Banner.Danger>The plan didn&rsquo;t load. Refresh the page to try again.</Banner.Danger>
      ) : (
        <p role="status">Loading the plan…</p>
      )}
    </section>
  );
}

function Usage({ plan: { plan, stores, staff, devices } }: { plan: PlanData }) {
  return (
    <dl className="text-muted-foreground grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
      <dt>Active stores</dt>
      <dd>
        {stores} of {plan.maxStores}
      </dd>
      <dt>People and open invites</dt>
      <dd>
        {staff} of {plan.maxStaff}
      </dd>
      <dt>Devices in use</dt>
      <dd>
        {devices} of {plan.maxDevices}
      </dd>
    </dl>
  );
}

interface Choice {
  plan: string;
  features: string[];
}

const choiceOf = (plan: PlanData): Choice => ({
  plan: plan.plan.key,
  features: plan.features.filter((feature) => feature.enabled).map((feature) => feature.key),
});

const sameChoice = (left: Choice, right: Choice) =>
  left.plan === right.plan &&
  left.features.length === right.features.length &&
  left.features.every((feature) => right.features.includes(feature));

const staleText =
  'Someone changed this tenant since you opened it. Reload to see its plan and features, then make your change again.';

function PlanForm({
  tenant,
  plan,
  plans,
  onChanged,
}: TenantPlanProps & { plan: PlanData; plans: Plan[] }) {
  const queryClient = useQueryClient();
  const session = useQuery(platformSessionQuery());
  const status = useRef<HTMLParagraphElement>(null);
  const [edit, setEdit] = useState<{ choice: Choice; from: Choice } | null>(null);
  const [refused, setRefused] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  const canChange = session.data?.isDemo === false && !tenant.isSeeded;
  const saved = choiceOf(plan);
  const choice = edit?.choice ?? saved;
  const stale = refused || (edit !== null && !sameChoice(edit.from, saved));

  function change(next: Partial<Choice>) {
    setAnnouncement('');
    setEdit((now) => ({
      choice: { ...(now?.choice ?? saved), ...next },
      from: now?.from ?? saved,
    }));
  }

  async function run(work: () => Promise<void>) {
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      await work();
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  const reload = () =>
    run(async () => {
      await queryClient.fetchQuery({ ...tenantPlanQuery(tenant.id), staleTime: 0 });
      setEdit(null);
      setRefused(false);
      status.current?.focus();
    });

  const save = () =>
    run(async () => {
      await queryClient.cancelQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
      const { data, error, response } = await platform.PUT(
        '/api/platform/tenants/{tenantId}/plan',
        {
          params: { path: { tenantId: tenant.id }, header: { 'If-Match': plan.etag } },
          body: choice,
        },
      );
      if (data) {
        onChanged(data.etag);
        queryClient.setQueryData(tenantPlanQuery(tenant.id).queryKey, data);
        setEdit(null);
        setAnnouncement('Plan and features saved.');
        await queryClient.invalidateQueries({
          queryKey: tenantQuery(tenant.id).queryKey,
          exact: true,
        });
        status.current?.focus();
      } else if (response.status === 412) {
        setRefused(true);
      } else {
        setMessage(problemMessage(response, error, "Couldn't save the plan. Try again."));
      }
    });

  function submit(event: FormEvent) {
    event.preventDefault();
    void save();
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-4">
      {stale ? (
        <Banner.QuietWarning>
          <span>{staleText}</span>{' '}
          <Button variant="secondary" disabled={busy} onClick={() => void reload()}>
            Reload plan
          </Button>
        </Banner.QuietWarning>
      ) : null}
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <p role="status" ref={status} tabIndex={-1} className="outline-none">
        {announcement}
        {stale ? <span className="sr-only">{staleText}</span> : null}
      </p>
      <Field.Root>
        <Field.Label>Plan</Field.Label>
        <Field.Select
          value={choice.plan}
          disabled={!canChange || busy}
          onChange={(event) => change({ plan: event.target.value })}
        >
          {plans.map((row) => (
            <option key={row.key} value={row.key}>
              {`${row.name}: ${row.maxStores} ${row.maxStores === 1 ? 'store' : 'stores'}, ${row.maxStaff} people, ${row.maxDevices} devices`}
            </option>
          ))}
        </Field.Select>
        <Field.Hint>
          A smaller plan removes nothing. It stops new stores and invites until there is room.
        </Field.Hint>
      </Field.Root>
      <fieldset disabled={!canChange || busy} className="flex flex-col gap-2">
        <legend className="mb-2 text-sm font-medium">Features</legend>
        {plan.features.map(({ key }) => (
          <label key={key} className="flex items-center gap-2 text-sm">
            <input
              type="checkbox"
              checked={choice.features.includes(key)}
              onChange={(event) =>
                change({
                  features: event.target.checked
                    ? [...choice.features, key]
                    : choice.features.filter((feature) => feature !== key),
                })
              }
            />
            {featureNames[key] ?? key}
          </label>
        ))}
      </fieldset>
      {canChange ? (
        <div>
          <Button type="submit" disabled={busy || stale}>
            {busy ? 'Saving…' : 'Save plan'}
          </Button>
        </div>
      ) : null}
    </form>
  );
}
