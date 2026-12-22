import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import {
  AuditEntries,
  AuditFilters,
  boundaryDay,
  dayBoundary,
  groupBySupportSession,
  type AuditEntry,
} from './audit-log';

const zone = process.env.TZ;
beforeEach(() => {
  process.env.TZ = 'America/Chicago';
});
afterEach(() => {
  if (zone === undefined) {
    delete process.env.TZ;
  } else {
    process.env.TZ = zone;
  }
});

const entry = (id: string, sessionId?: string, extra: Partial<AuditEntry> = {}): AuditEntry => ({
  id,
  at: '2026-12-01T09:00:00Z',
  actorType: sessionId ? 'platformStaff' : 'staffMember',
  actorName: sessionId ? 'Pat Support' : 'Sam',
  supportSessionId: sessionId ?? null,
  action: `test.${id}`,
  ...extra,
});

test('consecutive entries of one support session form one group, in order', () => {
  const groups = groupBySupportSession([
    entry('1', 's1'),
    entry('2', 's1'),
    entry('3'),
    entry('4', 's1'),
    entry('5', 's2'),
  ]);

  expect(
    groups.map((group) =>
      group.kind === 'entry'
        ? group.entry.id
        : `${group.sessionId}:${group.entries.map((e) => e.id).join(',')}`,
    ),
  ).toEqual(['s1:1,2', '3', 's1:4', 's2:5']);
});

test('a session group names the staff member who ran it and filters to it on request', async () => {
  const user = userEvent.setup();
  const show = vi.fn();
  render(
    <AuditEntries
      entries={[
        entry('ended', 's1', { actorType: 'system', actorName: 'Support session limits' }),
        entry('1', 's1', {
          reason: 'The owner asked',
          changes: { name: { before: 'A', after: 'B' } },
        }),
        entry('2'),
      ]}
      onShowSession={show}
    />,
  );

  const session = screen.getByRole('region', { name: 'Support session by Pat Support' });
  expect(within(session).getByText('Reason: The owner asked')).toBeVisible();
  expect(within(session).getByText(/"after": "B"/)).toBeInTheDocument();
  await user.click(within(session).getByRole('button', { name: 'Show only this session' }));
  expect(show).toHaveBeenCalledWith('s1');
  expect(screen.getByText('test.2')).toBeVisible();
});

test('a session group with no staff entry on the page is just a support session', () => {
  render(
    <AuditEntries
      entries={[entry('ended', 's1', { actorType: 'system', actorName: 'Support session limits' })]}
      onShowSession={() => {}}
    />,
  );

  expect(screen.getByRole('region', { name: 'Support session' })).toBeVisible();
});

test('no entries says so', () => {
  render(<AuditEntries entries={[]} onShowSession={() => {}} />);

  expect(screen.getByText('No entries match.')).toBeVisible();
});

test('the filters send only what was filled in, with days as the reader’s day boundaries', async () => {
  const user = userEvent.setup();
  const apply = vi.fn();
  render(<AuditFilters onApply={apply} />);

  await user.type(screen.getByLabelText('Action'), ' support. ');
  await user.selectOptions(screen.getByLabelText('Who'), 'platformStaff');
  await user.type(screen.getByLabelText('From'), '2026-12-01');
  await user.type(screen.getByLabelText('To'), '2026-12-01');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  expect(apply.mock.calls[0]![0]).toEqual({
    action: 'support.',
    actorType: 'platformStaff',
    from: '2026-12-01T06:00:00.000Z',
    to: '2026-12-02T06:00:00.000Z',
  });
});

test('the form shows the filters in use', () => {
  render(
    <AuditFilters
      applied={{
        action: 'store.',
        entityType: 'Store',
        entityKey: 'chicago',
        from: '2026-12-01T06:00:00.000Z',
        to: '2026-12-02T06:00:00.000Z',
      }}
      onApply={() => {}}
    />,
  );

  expect(screen.getByLabelText('Action')).toHaveValue('store.');
  expect(screen.getByLabelText('Entity key')).toHaveValue('chicago');
  expect(screen.getByLabelText('From')).toHaveValue('2026-12-01');
  expect(screen.getByLabelText('To')).toHaveValue('2026-12-01');
});

test('a key without a type, or a last day before the first, is refused and focused', async () => {
  const user = userEvent.setup();
  const apply = vi.fn();
  render(<AuditFilters onApply={apply} />);

  await user.type(screen.getByLabelText('Entity key'), 'chicago');
  await user.click(screen.getByRole('button', { name: 'Filter' }));
  expect(screen.getByText('Give the entity type with the key.')).toBeVisible();
  await vi.waitFor(() => expect(screen.getByLabelText('Entity key')).toHaveFocus());

  await user.clear(screen.getByLabelText('Entity key'));
  await user.type(screen.getByLabelText('From'), '2026-12-05');
  await user.type(screen.getByLabelText('To'), '2026-12-01');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  expect(apply).not.toHaveBeenCalled();
  expect(screen.getByText('The last day can’t be before the first.')).toBeVisible();
  await vi.waitFor(() => expect(screen.getByLabelText('To')).toHaveFocus());
});

test('an error found on Enter in its own field is read out: the field is left, then focused again', async () => {
  const user = userEvent.setup();
  render(<AuditFilters onApply={() => {}} />);
  const key = screen.getByLabelText('Entity key');
  const left = vi.fn();
  key.addEventListener('blur', left);

  await user.type(key, 'chicago{Enter}');

  expect(screen.getByText('Give the entity type with the key.')).toBeVisible();
  expect(left).toHaveBeenCalledTimes(1);
  await vi.waitFor(() => expect(key).toHaveFocus());
});

test('an empty day is no boundary, and a boundary goes back to its day', () => {
  expect(dayBoundary('', false)).toBeUndefined();
  expect(boundaryDay(undefined, true)).toBe('');
  expect(boundaryDay(dayBoundary('2026-03-08', true), true)).toBe('2026-03-08');
});
