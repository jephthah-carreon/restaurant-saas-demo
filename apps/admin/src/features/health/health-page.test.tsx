import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { fullSession, open, problem, serve } from '../../test/serve';
import { duration, jobName } from './health-labels';

const wait = { timeout: 10_000 };
const health = {
  checkedAt: '2026-12-20T09:00:00Z',
  jobs: [
    {
      job: 'AuditChainVerificationJob',
      status: 'running',
      startedAt: '2026-12-20T08:59:00Z',
      endedAt: null,
      intervalSeconds: 86400,
      late: false,
    },
    {
      job: 'EmailDeliveryJob',
      status: 'succeeded',
      startedAt: '2026-12-20T08:00:00Z',
      endedAt: '2026-12-20T08:00:01Z',
      intervalSeconds: 15,
      late: true,
    },
  ],
  problemRuns: [
    {
      id: 'r1',
      job: 'HeartbeatJob',
      status: 'failed',
      startedAt: '2026-12-19T08:00:00Z',
      error: 'SqlException: timeout',
    },
  ],
  outbox: { pending: 3, lagSeconds: 90, dead: 1 },
  email: { pending: 2, sent: 40, failed: 5 },
  migrations: { applied: 21, latest: '20261220030000_JobRuns', pending: ['20270101000000_Next'] },
  rateLimits: {
    countedSince: '2026-12-20T07:00:00Z',
    limits: [
      { limit: 'app-wide', perMinute: 600, perHour: null, rejected: 0, atOnce: null, perDay: null },
      {
        limit: 'demo-admin',
        perMinute: null,
        perHour: 10,
        rejected: 7,
        atOnce: null,
        perDay: null,
      },
      {
        limit: 'visitor-restaurants',
        perMinute: null,
        perHour: null,
        rejected: 0,
        atOnce: null,
        perDay: 1,
      },
      {
        limit: 'live-connections',
        perMinute: null,
        perHour: null,
        rejected: 2,
        atOnce: 20,
        perDay: null,
      },
    ],
  },
  backups: 'notSetUp',
};
const session = { 'GET /api/platform/auth/session': Response.json(fullSession) };

const region = (name: string) => within(screen.getByRole('region', { name }));

test('the health page shows jobs, outbox, email, migrations, limits and backups', async () => {
  serve({ ...session, 'GET /api/platform/health': Response.json(health) });
  open('/health');

  expect(
    await screen.findByRole('row', { name: /Email delivery Succeeded, next run is late/ }, wait),
  ).toHaveTextContent('15 seconds');
  expect(screen.getByRole('row', { name: /Audit chain verification Running/ })).toHaveTextContent(
    'Not recorded',
  );
  expect(screen.getByRole('row', { name: /Heartbeat Failed/ })).toHaveTextContent(
    'SqlException: timeout',
  );
  expect(region('Outbox').getByText('1 minute')).toBeVisible();
  expect(region('Email').getByText('40')).toBeVisible();
  expect(region('Database migrations').getByText('20270101000000_Next')).toBeVisible();
  expect(
    screen.getByRole('row', { name: 'Demo admin accounts No limit 10 No limit No limit 7' }),
  ).toBeVisible();
  expect(
    screen.getByRole('row', { name: 'Live connections No limit No limit No limit 20 2' }),
  ).toBeVisible();
  expect(region('Backups').getByText('Not set up yet.')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Health' })).toHaveAttribute('aria-current', 'page');
});

test('a new platform says what is missing', async () => {
  serve({
    ...session,
    'GET /api/platform/health': Response.json({
      ...health,
      jobs: [],
      problemRuns: [],
      outbox: { pending: 0, lagSeconds: 0, dead: 0 },
      migrations: { ...health.migrations, pending: [] },
    }),
  });
  open('/health');

  expect(await screen.findByText('No job has run yet.', {}, wait)).toBeVisible();
  expect(screen.getByText('No run failed or was cut short in the last 7 days.')).toBeVisible();
  expect(screen.getByText('None waiting')).toBeVisible();
});

test('Refresh loads new numbers, and a failed refresh keeps the last ones', async () => {
  const user = userEvent.setup();
  let answer: (response: Response) => void = () => {};
  serve({
    ...session,
    'GET /api/platform/health': [
      Response.json(health),
      () => new Promise<Response>((resolve) => (answer = resolve)),
      problem(500, 'server.error'),
    ],
  });
  open('/health');
  await screen.findByText('40', {}, wait);

  const refresh = screen.getByRole('button', { name: 'Refresh' });
  await user.click(refresh);
  await waitFor(() => expect(refresh).toHaveAttribute('aria-disabled', 'true'));
  expect(refresh).toBeEnabled();
  answer(Response.json({ ...health, email: { pending: 0, sent: 99, failed: 5 } }));
  expect(await screen.findByText('99', {}, wait)).toBeVisible();
  expect(screen.getByRole('button', { name: 'Refresh' })).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Refresh' }));

  expect(await screen.findByText(/the last ones loaded/, {}, wait)).toBeVisible();
  expect(screen.getByText('99')).toBeVisible();
});

test('a page that never loaded says so', async () => {
  serve({ ...session, 'GET /api/platform/health': problem(500, 'server.error') });
  open('/health');

  expect(
    await screen.findByText("The health page didn't load. Try again.", {}, wait),
  ).toBeVisible();
  expect(screen.queryByText('Loading health…')).not.toBeInTheDocument();
});

test.each([
  [1, '1 second'],
  [59, '59 seconds'],
  [60, '1 minute'],
  [7200, '2 hours'],
  [86400, '1 day'],
])('%i seconds reads as %s', (seconds, text) => {
  expect(duration(seconds)).toBe(text);
});

test('a job reads as words', () => {
  expect(jobName('JobRunRetentionJob')).toBe('Job run retention');
});
