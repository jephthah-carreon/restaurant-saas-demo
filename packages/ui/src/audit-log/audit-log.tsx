import { useId, useState, type FormEvent, type ReactNode } from 'react';
import { Button } from '../button/button';
import { Field } from '../field/field';

/** One audit entry as both apps receive it. */
export interface AuditEntry {
  id: string;
  tenantName?: string | null;
  /** An ISO date-time; the generated clients type date-times as unknown. */
  at: unknown;
  actorType: string;
  actorName: string;
  supportSessionId?: string | null;
  action: string;
  entityType?: string | null;
  entityKey?: string | null;
  changes?: unknown;
  reason?: string | null;
  ipAddress?: string | null;
}

/** A run of entries: one entry on its own, or consecutive entries of one support session. */
export type AuditGroup =
  | { kind: 'entry'; entry: AuditEntry }
  | { kind: 'session'; sessionId: string; entries: AuditEntry[] };

/** Groups consecutive entries of the same support session, keeping the list's order. */
export function groupBySupportSession(entries: readonly AuditEntry[]): AuditGroup[] {
  const groups: AuditGroup[] = [];
  for (const entry of entries) {
    const last = groups.at(-1);
    if (
      entry.supportSessionId &&
      last?.kind === 'session' &&
      last.sessionId === entry.supportSessionId
    ) {
      last.entries.push(entry);
    } else if (entry.supportSessionId) {
      groups.push({ kind: 'session', sessionId: entry.supportSessionId, entries: [entry] });
    } else {
      groups.push({ kind: 'entry', entry });
    }
  }

  return groups;
}

/** The filters both views share, as the API names them; empty fields are left out. */
export interface AuditFilterValues {
  action?: string;
  actorType?: string;
  entityType?: string;
  entityKey?: string;
  supportSessionId?: string;
  from?: string;
  to?: string;
}

const actorTypes = [
  ['', 'Anyone'],
  ['staffMember', 'Staff'],
  ['platformStaff', 'Platform staff'],
  ['customer', 'Customers'],
  ['device', 'Devices'],
  ['system', 'System'],
  ['anonymous', 'Not signed in'],
] as const;

/** A date input's day as the start of that day in the reader's time zone, or the start of the next day for an end. */
export function dayBoundary(day: string, end: boolean): string | undefined {
  if (!day) {
    return undefined;
  }

  const [year, month, date] = day.split('-').map(Number);
  return new Date(year!, month! - 1, date! + (end ? 1 : 0)).toISOString();
}

/** The date input's value for a boundary made by {@link dayBoundary}: the day itself, or the day before an end. */
export function boundaryDay(boundary: string | undefined, end: boolean): string {
  if (!boundary) {
    return '';
  }

  const day = new Date(boundary);
  if (end) {
    day.setDate(day.getDate() - 1);
  }

  const pad = (value: number) => String(value).padStart(2, '0');
  return `${day.getFullYear()}-${pad(day.getMonth() + 1)}-${pad(day.getDate())}`;
}

/**
 * The filter form, filled from `applied`: change its `key` when the filters change from outside the form, not on its
 * own submit, which would remount it and lose focus. `children` adds a view's own fields, such as the platform's tenant filter; `onApply` gets the form's data too, to read them.
 */
export function AuditFilters({
  applied = {},
  onApply,
  children,
}: {
  applied?: AuditFilterValues;
  onApply: (values: AuditFilterValues, form: FormData) => void;
  children?: ReactNode;
}) {
  const [errors, setErrors] = useState<{ entityKey?: string; to?: string }>({});

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const text = (name: string) => {
      const value = form.get(name);
      return (typeof value === 'string' ? value.trim() : '') || undefined;
    };
    const from = dayBoundary(text('from') ?? '', false);
    const to = dayBoundary(text('to') ?? '', true);
    const found: { entityKey?: string; to?: string } = {};
    if (text('entityKey') && !text('entityType')) {
      found.entityKey = 'Give the entity type with the key.';
    }

    if (from && to && from >= to) {
      found.to = 'The last day can’t be before the first.';
    }

    setErrors(found);
    const first = found.entityKey ? 'entityKey' : found.to ? 'to' : undefined;
    if (first) {
      const field = event.currentTarget.elements.namedItem(first);
      if (field instanceof HTMLElement) {
        refocus(field);
      }

      return;
    }
    const values: AuditFilterValues = {};
    for (const [key, value] of Object.entries({
      action: text('action'),
      actorType: text('actorType'),
      entityType: text('entityType'),
      entityKey: text('entityKey'),
      from,
      to,
    })) {
      if (value !== undefined) {
        values[key as keyof AuditFilterValues] = value;
      }
    }

    onApply(values, form);
  }

  return (
    <form
      onSubmit={submit}
      aria-label="Filter the audit log"
      className="flex flex-wrap items-end gap-3"
    >
      <Field.Root>
        <Field.Label>Action</Field.Label>
        <Field.Control
          name="action"
          placeholder="store.updated or support."
          defaultValue={applied.action}
        />
      </Field.Root>
      <Field.Root>
        <Field.Label>Who</Field.Label>
        <Field.Select name="actorType" defaultValue={applied.actorType ?? ''}>
          {actorTypes.map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </Field.Select>
      </Field.Root>
      <Field.Root>
        <Field.Label>Entity type</Field.Label>
        <Field.Control name="entityType" placeholder="Store" defaultValue={applied.entityType} />
      </Field.Root>
      <Field.Root error={errors.entityKey}>
        <Field.Label>Entity key</Field.Label>
        <Field.Control name="entityKey" defaultValue={applied.entityKey} />
        <Field.Error />
      </Field.Root>
      <Field.Root>
        <Field.Label>From</Field.Label>
        <Field.Control name="from" type="date" defaultValue={boundaryDay(applied.from, false)} />
      </Field.Root>
      <Field.Root error={errors.to}>
        <Field.Label>To</Field.Label>
        <Field.Control name="to" type="date" defaultValue={boundaryDay(applied.to, true)} />
        <Field.Error />
      </Field.Root>
      {children}
      <Button type="submit">Filter</Button>
    </form>
  );
}

const time = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'medium' });

/** The entries, newest first, with each support session's run grouped under a heading. */
export function AuditEntries({
  entries,
  onShowSession,
}: {
  entries: readonly AuditEntry[];
  onShowSession: (sessionId: string) => void;
}) {
  if (entries.length === 0) {
    return <p>No entries match.</p>;
  }

  return (
    <ul aria-label="Audit entries" className="flex flex-col gap-3">
      {groupBySupportSession(entries).map((group) =>
        group.kind === 'entry' ? (
          <li key={group.entry.id} className="border-border rounded-md border p-3">
            <EntryLine entry={group.entry} />
          </li>
        ) : (
          <li
            key={`${group.sessionId}-${group.entries[0]!.id}`}
            className="rounded-md border border-amber-300 p-3"
          >
            <SessionGroup group={group} onShowSession={onShowSession} />
          </li>
        ),
      )}
    </ul>
  );
}

/** Focuses a field after its error renders, leaving it first so a screen reader reads the error with it. */
export function refocus(field: HTMLElement) {
  field.blur();
  setTimeout(() => field.focus(), 0);
}

function SessionGroup({
  group,
  onShowSession,
}: {
  group: Extract<AuditGroup, { kind: 'session' }>;
  onShowSession: (sessionId: string) => void;
}) {
  const headingId = useId();
  // Newest first, and a session's end is recorded by the system or whoever ended it: name the platform staff member.
  const staff = group.entries.find((entry) => entry.actorType === 'platformStaff');
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id={headingId} className="font-medium">
          {staff ? `Support session by ${staff.actorName}` : 'Support session'}
        </h2>
        <Button variant="ghost" onClick={() => onShowSession(group.sessionId)}>
          Show only this session
        </Button>
      </div>
      <ul className="flex flex-col gap-2">
        {group.entries.map((entry) => (
          <li key={entry.id} className="border-border border-t pt-2">
            <EntryLine entry={entry} />
          </li>
        ))}
      </ul>
    </section>
  );
}

function EntryLine({ entry }: { entry: AuditEntry }) {
  return (
    <div className="flex flex-col gap-1 text-sm">
      <p>
        <span className="font-medium">{entry.action}</span>
        {entry.entityType
          ? ` on ${entry.entityType}${entry.entityKey ? ` ${entry.entityKey}` : ''}`
          : ''}
      </p>
      <p className="text-muted-foreground">
        {time.format(new Date(String(entry.at)))}, {entry.actorName}
        {entry.tenantName ? `, ${entry.tenantName}` : ''}
        {entry.ipAddress ? `, from ${entry.ipAddress}` : ''}
      </p>
      {entry.reason ? <p>Reason: {entry.reason}</p> : null}
      {entry.changes !== null && entry.changes !== undefined ? (
        <details>
          <summary className="cursor-pointer">Changes</summary>
          <pre className="bg-muted mt-1 overflow-x-auto rounded p-2 text-xs">
            {JSON.stringify(entry.changes, null, 2)}
          </pre>
        </details>
      ) : null}
    </div>
  );
}
