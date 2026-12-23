import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { clockHour, shortDay } from '../../shared/dates';
import { austin, chicago, open, owner, problem, serve } from '../../test/serve';

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const manager = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['stores.read', 'stores.hours.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  }),
};
const path = `/api/backoffice/stores/${chicago.id}/hours`;
const base = {
  storeId: chicago.id,
  storeName: 'Chicago',
  timeZone: 'America/Chicago',
  periods: [
    { day: 'monday', opensAt: '11:00', closesAt: '14:30' },
    { day: 'monday', opensAt: '17:00', closesAt: '22:00' },
    { day: 'friday', opensAt: '17:00', closesAt: '01:00' },
  ],
  isOpen: true,
  closeoutHour: 4,
  closeoutChange: null as { currentHour: number; appliesOn: string } | null,
  canChange: true,
  readOnlyReason: null as string | null,
  etag: '"h-1"',
};
const hours = (extra: Partial<typeof base> = {}) => Response.json({ ...base, ...extra });
const group = (name: string) => screen.findByRole('group', { name }, wait);
const type = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } });

test('the week shows split shifts, late closing and closed days', async () => {
  serve({ ...manager, [`GET ${path}`]: hours() });
  open('/manage/hours');

  const second = await group('Monday, hours 2');
  expect(within(second).getByLabelText('Opens')).toHaveValue('17:00');
  expect(within(second).getByLabelText('Closes')).toHaveValue('22:00');
  expect(within(second).queryByText('The next day')).toBeNull();
  const [friday] = screen.getAllByRole('group', { name: 'Friday' });
  expect(within(friday!).getByText('The next day')).toBeVisible();
  expect(within(await group('Sunday')).getByText('Closed')).toBeVisible();
  expect(screen.getByText(/^Open now\..*America\/Chicago\.$/)).toBeVisible();
  expect(screen.getByLabelText('Trading day ends at')).toHaveValue('4');
  expect(
    screen.getByText(/Applies from tomorrow’s trading day; past sales are unchanged\./),
  ).toBeVisible();
  expect(screen.getByRole('link', { name: 'Opening hours' })).toHaveAttribute(
    'aria-current',
    'page',
  );
});

test('hours are added, removed and saved with the closeout hour', async () => {
  const user = userEvent.setup();
  const ifMatch: (string | null)[] = [];
  const sent = serve({
    ...manager,
    [`GET ${path}`]: hours(),
    [`PUT ${path}`]: async (request: Request) => {
      ifMatch.push(request.headers.get('If-Match'));
      const body = (await request.json()) as Partial<typeof base>;
      return hours({
        ...body,
        etag: '"h-2"',
        closeoutChange: { currentHour: 4, appliesOn: '2026-12-24' },
      });
    },
  });
  open('/manage/hours');

  await user.click(
    await screen.findByRole('button', { name: 'Remove hours: Monday, hours 1' }, wait),
  );
  expect(screen.getAllByRole('group', { name: 'Monday' })[0]).toHaveFocus();
  await user.click(screen.getByRole('button', { name: 'Add hours on Sunday' }));
  const sunday = screen.getAllByRole('group', { name: 'Sunday' })[1]!;
  expect(within(sunday).getByLabelText('Opens')).toHaveFocus();
  type(within(sunday).getByLabelText('Opens'), '10:00');
  type(within(sunday).getByLabelText('Closes'), '21:00');
  await user.selectOptions(screen.getByLabelText('Trading day ends at'), clockHour(6));
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));

  expect(await screen.findByText('Opening hours saved.')).toHaveFocus();
  expect(
    screen.getByText(
      `Trading days end at ${clockHour(4)} until the one of ${shortDay('2026-12-24')}.`,
    ),
  ).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));
  await waitFor(() => expect(ifMatch).toEqual(['"h-1"', '"h-2"']));
  expect(sent.find(({ method }) => method === 'PUT')?.body).toEqual({
    closeoutHour: 6,
    periods: [
      { day: 'monday', opensAt: '17:00', closesAt: '22:00' },
      { day: 'friday', opensAt: '17:00', closesAt: '01:00' },
      { day: 'sunday', opensAt: '10:00', closesAt: '21:00' },
    ],
  });
});

test('a closeout hour changed after a save is sent with the next one', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: hours(),
    [`PUT ${path}`]: async (request: Request) =>
      hours((await request.json()) as Partial<typeof base>),
  });
  open('/manage/hours');

  await user.click(await screen.findByRole('button', { name: 'Save opening hours' }, wait));
  expect(await screen.findByText('Opening hours saved.')).toHaveFocus();
  await user.selectOptions(screen.getByLabelText('Trading day ends at'), clockHour(6));
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));

  await waitFor(() =>
    expect(
      sent
        .filter(({ method }) => method === 'PUT')
        .map(({ body }) => (body as typeof base).closeoutHour),
    ).toEqual([4, 6]),
  );
});

test('a refused save takes the earlier success message away', async () => {
  const user = userEvent.setup();
  serve({
    ...manager,
    [`GET ${path}`]: hours(),
    [`PUT ${path}`]: [hours(), problem(412, 'request.precondition_failed')],
  });
  open('/manage/hours');

  await user.click(await screen.findByRole('button', { name: 'Save opening hours' }, wait));
  expect(await screen.findByText('Opening hours saved.')).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));

  expect(await screen.findByRole('button', { name: 'Reload' })).toBeVisible();
  expect(screen.queryByText('Opening hours saved.')).toBeNull();
});

test('an empty time and overlapping hours are said at their own field', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: hours(),
    [`PUT ${path}`]: problem(400, 'request.invalid', {
      errors: {
        'Periods[1].OpensAt': ['The store is already open then. Change one of the times.'],
      },
    }),
  });
  open('/manage/hours');
  const second = await group('Monday, hours 2');

  type(within(second).getByLabelText('Opens'), '');
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));
  expect(await within(second).findByText('Enter a time.')).toBeVisible();
  expect(sent.some(({ method }) => method === 'PUT')).toBe(false);

  type(within(second).getByLabelText('Opens'), '12:00');
  await waitFor(() => expect(within(second).queryByText('Enter a time.')).toBeNull());
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));

  expect(await within(second).findByText(/already open then/)).toBeVisible();
  expect(within(second).getByLabelText('Opens')).toHaveFocus();
});

test('a day has room for three sets of hours', async () => {
  const user = userEvent.setup();
  serve({ ...manager, [`GET ${path}`]: hours() });
  open('/manage/hours');

  await user.click(await screen.findByRole('button', { name: 'Add hours on Monday' }, wait));

  expect(screen.queryByRole('button', { name: 'Add hours on Monday' })).toBeNull();
});

test('hours someone else changed offer a reload', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...manager,
    [`GET ${path}`]: [
      hours(),
      hours({
        etag: '"h-9"',
        closeoutHour: 2,
        periods: [{ day: 'sunday', opensAt: '09:00', closesAt: '12:00' }],
      }),
    ],
    [`PUT ${path}`]: problem(412, 'request.precondition_failed'),
  });
  open('/manage/hours');

  await user.selectOptions(
    await screen.findByLabelText('Trading day ends at', {}, wait),
    clockHour(6),
  );
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));
  await user.click(await screen.findByRole('button', { name: 'Reload' }));

  await waitFor(() => expect(screen.getByLabelText('Opens')).toHaveValue('09:00'));
  expect(screen.getByLabelText('Trading day ends at')).toHaveValue('2');
  expect(screen.getByLabelText('Trading day ends at')).toHaveFocus();

  await user.click(screen.getByRole('button', { name: 'Add hours on Monday' }));
  const monday = screen.getAllByRole('group', { name: 'Monday' })[1]!;
  type(within(monday).getByLabelText('Opens'), '10:00');
  type(within(monday).getByLabelText('Closes'), '11:00');
  await user.click(screen.getByRole('button', { name: 'Save opening hours' }));
  await waitFor(() =>
    expect(sent.filter(({ method }) => method === 'PUT').at(-1)?.body).toEqual({
      closeoutHour: 2,
      periods: [
        { day: 'sunday', opensAt: '09:00', closesAt: '12:00' },
        { day: 'monday', opensAt: '10:00', closesAt: '11:00' },
      ],
    }),
  );
});

test('someone who can only look sees the week without buttons', async () => {
  serve({
    ...manager,
    [`GET ${path}`]: hours({
      canChange: false,
      readOnlyReason: "Your role can't change opening hours.",
    }),
  });
  open('/manage/hours');

  expect(await screen.findByText("Your role can't change opening hours.", {}, wait)).toBeVisible();
  expect(screen.getAllByLabelText('Opens')[0]).toBeDisabled();
  expect(screen.queryByRole('button', { name: /^(Add|Remove|Save)/ })).toBeNull();
});

test('someone with several stores picks one first', async () => {
  const user = userEvent.setup();
  serve({
    'GET /api/backoffice/me': Response.json({ ...owner, permissions: ['stores.read'] }),
    [`GET /api/backoffice/stores/${austin.id}/hours`]: hours({ storeName: 'Austin' }),
  });
  open('/manage/hours');

  await user.click(await screen.findByRole('button', { name: 'Austin' }, wait));

  expect(screen.getByRole('heading', { level: 1, name: 'Opening hours at Austin' })).toHaveFocus();
});

test('opening the page again shows the week as it is now', async () => {
  const user = userEvent.setup();
  const later = { day: 'monday', opensAt: '09:00', closesAt: '14:30' };
  serve({
    ...manager,
    [`GET ${path}`]: [hours(), hours({ periods: [later], etag: '"h-2"' })],
  });
  open('/manage/hours');
  expect(within(await group('Monday, hours 1')).getByLabelText('Opens')).toHaveValue('11:00');

  await user.click(screen.getAllByRole('link', { name: 'Home' })[0]!);
  await waitFor(() => expect(screen.queryByLabelText('Opens')).toBeNull());
  await user.click(screen.getByRole('link', { name: 'Opening hours' }));

  await waitFor(
    () =>
      expect(
        screen.getAllByLabelText('Opens').map((field) => (field as HTMLInputElement).value),
      ).toEqual(['09:00']),
    wait,
  );
});
