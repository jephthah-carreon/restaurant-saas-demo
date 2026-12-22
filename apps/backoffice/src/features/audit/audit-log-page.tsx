import { AuditEntries, AuditFilters, type AuditFilterValues } from '@demo/ui/audit-log';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { infiniteQueryOptions, useInfiniteQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { backoffice, ProblemError, read } from '../../shared/api';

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
    // Coming back to the tab would reload every page already loaded, one after another.
    refetchOnWindowFocus: false,
    // A permission taken away mid-session shows the refusal page, as other screens do.
    throwOnError: (error) => error instanceof ProblemError && error.status === 403,
  });
}

export function AuditLogPage() {
  const [filters, setFilters] = useState<AuditFilterValues>({});
  // Bumped when the filters change from outside the form, so it shows them; Filter itself keeps the form and its focus.
  const [formKey, setFormKey] = useState(0);
  const log = useInfiniteQuery(auditLogQuery(filters));
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');
  const entries = log.data?.pages.flatMap((page) => page.entries) ?? [];

  async function loadMore() {
    const result = await log.fetchNextPage();
    if (!result.isFetchNextPageError) {
      const shown = result.data?.pages.reduce((count, page) => count + page.entries.length, 0) ?? 0;
      setAnnouncement(`Showing ${shown} entries.`);
      status.current?.focus();
    }
  }

  function apply(next: AuditFilterValues) {
    setAnnouncement('');
    setFilters(next);
  }

  // The button that changed the filters goes away with the old list, so the page heading takes focus.
  const heading = useRef<HTMLHeadingElement>(null);

  function replace(next: AuditFilterValues) {
    apply(next);
    setFormKey((key) => key + 1);
    heading.current?.focus();
  }

  return (
    <div className="flex max-w-4xl flex-col gap-6">
      <div>
        <h1 ref={heading} tabIndex={-1} className="text-2xl font-semibold outline-none">
          Audit log
        </h1>
        <p className="text-muted-foreground mt-1">
          Every change in your restaurant, newest first, including what support sessions did and
          why.
        </p>
      </div>
      <AuditFilters
        key={formKey}
        applied={filters}
        onApply={(values) =>
          apply({
            ...values,
            ...(filters.supportSessionId ? { supportSessionId: filters.supportSessionId } : {}),
          })
        }
      />
      {filters.supportSessionId ? (
        <Banner.Info>
          Showing one support session.{' '}
          <Button variant="ghost" onClick={() => replace({})}>
            Show everything
          </Button>
        </Banner.Info>
      ) : null}
      {log.isPending ? (
        <p role="status">Loading the audit log…</p>
      ) : log.isError && entries.length === 0 ? (
        <Banner.Danger>
          {log.error instanceof ProblemError && log.error.status === 400
            ? 'Those filters weren’t accepted. Change them and try again.'
            : 'The audit log didn’t load. Refresh the page to try again.'}
        </Banner.Danger>
      ) : (
        <>
          <AuditEntries
            entries={entries}
            onShowSession={(supportSessionId) => replace({ supportSessionId })}
          />
          <p ref={status} tabIndex={-1} role="status" className="outline-none">
            {announcement}
          </p>
          {log.isFetchNextPageError ? (
            <Banner.Danger>More entries didn&rsquo;t load. Try again.</Banner.Danger>
          ) : null}
          {log.hasNextPage ? (
            <Button
              variant="secondary"
              className="self-start"
              disabled={log.isFetchingNextPage}
              onClick={() => void loadMore()}
            >
              {log.isFetchingNextPage ? 'Loading…' : 'Load more'}
            </Button>
          ) : null}
        </>
      )}
    </div>
  );
}
