import type { PlatformSchemas } from '@demo/api-client/platform';
import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { AuditEntries, AuditFilters, type AuditFilterValues } from '@demo/ui/audit-log';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import {
  infiniteQueryOptions,
  useInfiniteQuery,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { platform, SessionEndedError } from '../../shared/api';
import { platformSessionKey, platformSessionQuery } from '../../shared/session';

type Filters = AuditFilterValues & { tenant?: string };
type Verified = PlatformSchemas['AuditVerifyResponse'];

export function platformAuditQuery(filters: Filters) {
  return infiniteQueryOptions({
    queryKey: ['platform', 'audit', filters] as const,
    queryFn: async ({ pageParam }) => {
      const { data, response } = await platform.GET('/api/platform/audit', {
        params: { query: { ...filters, ...(pageParam ? { cursor: pageParam } : {}) } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The audit log failed to load: ${response.status}`);
      }

      return data;
    },
    initialPageParam: '',
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  });
}

export function PlatformAuditPage() {
  const [filters, setFilters] = useState<Filters>({});
  const log = useInfiniteQuery(platformAuditQuery(filters));
  const session = useQuery(platformSessionQuery());
  const entries = log.data?.pages.flatMap((page) => page.entries) ?? [];

  return (
    <div className="flex max-w-4xl flex-col gap-6">
      <div>
        <h1 className="text-3xl font-semibold">Audit log</h1>
        <p className="text-muted-foreground mt-1">
          Every restaurant&rsquo;s entries and the platform&rsquo;s own, newest first.
        </p>
      </div>
      {session.data?.isDemo === false ? <VerifyChains /> : null}
      <AuditFilters
        onApply={(values, form) => {
          const field = form.get('tenant');
          const tenant = typeof field === 'string' ? field.trim() : '';
          setFilters({ ...values, ...(tenant ? { tenant } : {}) });
        }}
      >
        <TenantFilter />
      </AuditFilters>
      {filters.supportSessionId ? (
        <Banner.Info>
          Showing one support session.{' '}
          <Button variant="ghost" onClick={() => setFilters({})}>
            Show everything
          </Button>
        </Banner.Info>
      ) : null}
      {log.isPending ? (
        <p role="status">Loading the audit log…</p>
      ) : log.isError && entries.length === 0 ? (
        <Banner.Danger>
          The audit log didn&rsquo;t load. Check the filters and try again.
        </Banner.Danger>
      ) : (
        <>
          <AuditEntries
            entries={entries}
            onShowSession={(supportSessionId) => setFilters({ supportSessionId })}
          />
          {log.isFetchNextPageError ? (
            <Banner.Danger>More entries didn&rsquo;t load. Try again.</Banner.Danger>
          ) : null}
          {log.hasNextPage ? (
            <Button
              variant="secondary"
              className="self-start"
              disabled={log.isFetchingNextPage}
              onClick={() => void log.fetchNextPage()}
            >
              {log.isFetchingNextPage ? 'Loading…' : 'Load more'}
            </Button>
          ) : null}
        </>
      )}
    </div>
  );
}

function TenantFilter() {
  return (
    <Field.Root>
      <Field.Label>Tenant</Field.Label>
      <Field.Control name="tenant" placeholder="A tenant id, or platform" />
    </Field.Root>
  );
}

function VerifyChains() {
  const queryClient = useQueryClient();
  const status = useRef<HTMLParagraphElement>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Verified | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  async function verify() {
    setBusy(true);
    setMessage(null);
    setResult(null);
    try {
      const { data, error, response } = await platform.POST('/api/platform/audit/verify');
      if (data) {
        setResult(data);
        status.current?.focus();
      } else if (response.status === 401) {
        queryClient.setQueryData(platformSessionKey, null);
      } else {
        setMessage(problemMessage(response, error, "The check didn't run. Try again."));
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col gap-2">
      <Button
        variant="secondary"
        className="self-start"
        disabled={busy}
        onClick={() => void verify()}
      >
        {busy ? 'Checking…' : 'Verify every chain now'}
      </Button>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {result && result.breaks.length === 0 ? 'Every audit chain checks out.' : ''}
      </p>
      {result && result.breaks.length > 0 ? (
        <Banner.Danger>
          {result.breaks.length} chain{result.breaks.length === 1 ? ' is' : 's are'} broken:{' '}
          {result.breaks
            .map(
              (found) =>
                `${found.tenantId ?? 'the platform'} at entry ${found.seq} (${found.problem})`,
            )
            .join('; ')}
        </Banner.Danger>
      ) : null}
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
    </div>
  );
}
