import { PageTitle } from '@demo/ui/page-title';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { DataTable, dataTableColumns } from '@demo/ui/data-table';
import { useQuery } from '@tanstack/react-query';
import { useId, type ReactNode } from 'react';
import { duration, jobName, limitNames, runStatusNames } from './health-labels';
import { healthQuery, type Health } from './health-query';

const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'medium' });
// The API client types date-times as unknown.
const at = (instant: unknown) => dateTime.format(new Date(String(instant)));

const jobHelper = dataTableColumns<Health['jobs'][number]>();
const jobColumns = jobHelper.columns([
  jobHelper.accessor('job', { header: 'Job', cell: (info) => jobName(info.getValue()) }),
  jobHelper.accessor('status', {
    header: 'Last run',
    cell: (info) =>
      `${runStatusNames[info.getValue()]}${info.row.original.late ? ', next run is late' : ''}`,
  }),
  jobHelper.accessor('startedAt', { header: 'Started', cell: (info) => at(info.getValue()) }),
  jobHelper.accessor('endedAt', {
    header: 'Ended',
    cell: (info) => {
      const ended = info.getValue();
      return ended ? at(ended) : 'Not recorded';
    },
  }),
  jobHelper.accessor('intervalSeconds', {
    header: 'Runs every',
    cell: (info) => duration(info.getValue()),
  }),
]);

const runHelper = dataTableColumns<Health['problemRuns'][number]>();
const runColumns = runHelper.columns([
  runHelper.accessor('job', { header: 'Job', cell: (info) => jobName(info.getValue()) }),
  runHelper.accessor('status', {
    header: 'Outcome',
    cell: (info) => runStatusNames[info.getValue()],
  }),
  runHelper.accessor('startedAt', { header: 'Started', cell: (info) => at(info.getValue()) }),
  runHelper.accessor('error', { header: 'Error', cell: (info) => info.getValue() ?? '' }),
]);

const limitHelper = dataTableColumns<Health['rateLimits']['limits'][number]>();
const limitColumns = limitHelper.columns([
  limitHelper.accessor('limit', {
    header: 'Limit',
    cell: (info) => limitNames[info.getValue()] ?? info.getValue(),
  }),
  limitHelper.accessor('perMinute', {
    header: 'Per minute',
    cell: (info) => info.getValue() ?? 'No limit',
  }),
  limitHelper.accessor('perHour', {
    header: 'Per hour',
    cell: (info) => info.getValue() ?? 'No limit',
  }),
  limitHelper.accessor('perDay', {
    header: 'Per day',
    cell: (info) => info.getValue() ?? 'No limit',
  }),
  limitHelper.accessor('atOnce', {
    header: 'At once',
    cell: (info) => info.getValue() ?? 'No limit',
  }),
  limitHelper.accessor('rejected', { header: 'Refused' }),
]);

export function HealthPage() {
  const health = useQuery(healthQuery());

  return (
    <div className="flex max-w-5xl flex-col gap-8">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <PageTitle>Health · Admin</PageTitle>
          <h1 className="text-3xl font-semibold">Health</h1>
          <p role="status" className="text-muted-foreground mt-1">
            {health.data
              ? `As of ${at(health.data.checkedAt)}`
              : health.isPending
                ? 'Loading health…'
                : null}
          </p>
        </div>
        <Button
          variant="secondary"
          disabled={health.isFetching}
          focusableWhenDisabled
          onClick={() => void health.refetch()}
        >
          Refresh
        </Button>
      </div>
      {health.isError ? (
        <Banner.Danger>
          {health.data
            ? "The numbers didn't refresh, so these are the last ones loaded. Try again."
            : "The health page didn't load. Try again."}
        </Banner.Danger>
      ) : null}
      {health.data ? <Sections health={health.data} /> : null}
    </div>
  );
}

function Sections({ health }: { health: Health }) {
  const { jobs, problemRuns, outbox, email, migrations, rateLimits } = health;
  return (
    <>
      <Section title="Jobs">
        <DataTable.Root data={jobs} columns={jobColumns}>
          <DataTable.Table caption="Newest run of each job" />
          <DataTable.Empty>No job has run yet.</DataTable.Empty>
        </DataTable.Root>
        <DataTable.Root data={problemRuns} columns={runColumns}>
          <DataTable.Table caption="Failed and cut short runs, last 7 days, newest 5 of each job" />
          <DataTable.Empty>No run failed or was cut short in the last 7 days.</DataTable.Empty>
        </DataTable.Root>
      </Section>
      <Section title="Outbox">
        <Facts
          facts={[
            ['Waiting', outbox.pending],
            [
              'Oldest has waited',
              outbox.pending === 0 ? 'None waiting' : duration(outbox.lagSeconds),
            ],
            ['Given up on', outbox.dead],
          ]}
        />
      </Section>
      <Section title="Email">
        <Facts
          facts={[
            ['Waiting', email.pending],
            ['Sent, queued in the last 24 hours', email.sent],
            ['Failed, queued in the last 24 hours', email.failed],
          ]}
        />
      </Section>
      <Section title="Database migrations">
        <Facts
          facts={[
            ['Applied', migrations.applied],
            ['Newest', migrations.latest ?? 'None'],
            ['Not applied', migrations.pending.join(', ') || 'None'],
          ]}
        />
      </Section>
      <Section title="Rate limits">
        <p className="text-muted-foreground text-sm">
          Requests allowed from one address. Refused requests are counted since{' '}
          {at(rateLimits.countedSince)}, when the API started.
        </p>
        <DataTable.Root data={rateLimits.limits} columns={limitColumns}>
          <DataTable.Table caption="Rate limits" />
        </DataTable.Root>
      </Section>
      <Section title="Backups">
        <p>Not set up yet.</p>
      </Section>
    </>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  const heading = useId();
  return (
    <section aria-labelledby={heading} className="flex flex-col gap-4">
      <h2 id={heading} className="text-xl font-semibold">
        {title}
      </h2>
      {children}
    </section>
  );
}

function Facts({ facts }: { facts: [label: string, value: string | number][] }) {
  return (
    <dl className="grid gap-x-6 gap-y-2 sm:grid-cols-[max-content_1fr]">
      {facts.map(([label, value]) => (
        <div key={label} className="contents">
          <dt className="text-muted-foreground">{label}</dt>
          <dd className="break-words">{value}</dd>
        </div>
      ))}
    </dl>
  );
}
