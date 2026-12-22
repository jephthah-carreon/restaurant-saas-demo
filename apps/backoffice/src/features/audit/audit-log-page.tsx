import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { AuditEntries, AuditFilters, type AuditFilterValues } from '@demo/ui/audit-log';
import { infiniteQueryOptions, useInfiniteQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { backoffice, read } from '../../shared/api';

export function auditLogQuery(filters: AuditFilterValues) {
  return infiniteQueryOptions({
    queryKey: ['audit', filters] as const,
    queryFn: async ({ pageParam }) =>
      read(
        await backoffice.GET('/api/backoffice/audit', {
          params: { query: { ...filters, ...(pageParam ? { cursor: pageParam } : {}) } },
        }),
      ),
    initialPageParam: '',
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  });
}

export function AuditLogPage() {
  const [filters, setFilters] = useState<AuditFilterValues>({});
  const log = useInfiniteQuery(auditLogQuery(filters));
  const entries = log.data?.pages.flatMap((page) => page.entries) ?? [];

  return (
    <div className="flex max-w-4xl flex-col gap-6">
      <div>
        <h1 className="text-2xl font-semibold">Audit log</h1>
        <p className="text-muted-foreground mt-1">
          Every change in your restaurant, newest first, including what support sessions did and
          why.
        </p>
      </div>
      <AuditFilters onApply={setFilters} />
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
          The audit log didn&rsquo;t load. Refresh the page to try again.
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
