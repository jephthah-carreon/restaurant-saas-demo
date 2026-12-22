import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import {
  AuditEntries,
  AuditFilters,
  dayBoundary,
  groupBySupportSession,
  type AuditEntry,
} from './audit-log';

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

test('a session group names who ran it and filters to it on request', async () => {
  const user = userEvent.setup();
  const show = vi.fn();
  render(
    <AuditEntries
      entries={[
        entry('1', 's1', {
          reason: 'The owner asked',
          changes: { name: { before: 'A', after: 'B' } },
        }),
        entry('2'),
      ]}
      onShowSession={show}
    />,
  );

  const session = screen.getByRole('region', { name: 'Support session s1' });
  expect(
    within(session).getByRole('heading', { name: 'Support session by Pat Support' }),
  ).toBeVisible();
  expect(within(session).getByText('Reason: The owner asked')).toBeVisible();
  expect(within(session).getByText(/"after": "B"/)).toBeInTheDocument();
  await user.click(within(session).getByRole('button', { name: 'Show only this session' }));
  expect(show).toHaveBeenCalledWith('s1');
  expect(screen.getByText('test.2')).toBeVisible();
});

test('no entries says so', () => {
  render(<AuditEntries entries={[]} onShowSession={() => {}} />);

  expect(screen.getByText('No entries match.')).toBeVisible();
});

test('the filters send only what was filled in, with days as local day boundaries', async () => {
  const user = userEvent.setup();
  const apply = vi.fn();
  render(<AuditFilters onApply={apply} />);

  await user.type(screen.getByLabelText('Action'), ' support. ');
  await user.type(screen.getByLabelText('Entity key'), 'ignored without a type');
  await user.selectOptions(screen.getByLabelText('Who'), 'platformStaff');
  await user.type(screen.getByLabelText('From'), '2026-12-01');
  await user.type(screen.getByLabelText('To'), '2026-12-01');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  expect(apply.mock.calls[0]![0]).toEqual({
    action: 'support.',
    actorType: 'platformStaff',
    from: new Date(2026, 11, 1).toISOString(),
    to: new Date(2026, 11, 2).toISOString(),
  });
});

test('a last day before the first is refused', async () => {
  const user = userEvent.setup();
  const apply = vi.fn();
  render(<AuditFilters onApply={apply} />);

  await user.type(screen.getByLabelText('From'), '2026-12-05');
  await user.type(screen.getByLabelText('To'), '2026-12-01');
  await user.click(screen.getByRole('button', { name: 'Filter' }));

  expect(apply).not.toHaveBeenCalled();
  expect(screen.getByText('The last day can’t be before the first.')).toBeVisible();
});

test('an empty day is no boundary', () => {
  expect(dayBoundary('', false)).toBeUndefined();
});
