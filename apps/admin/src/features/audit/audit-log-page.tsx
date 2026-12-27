import { PageTitle } from '@demo/ui/page-title';
import type { PlatformSchemas } from '@demo/api-client/platform';
import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { AuditEntries, AuditFilters, refocus, type AuditFilterValues } from '@demo/ui/audit-log';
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
        throw new AuditLoadError(response.status);
      }

      return data;
    },
    initialPageParam: '',
    getNextPageParam: (page) => page.nextCursor ?? undefined,
    // Coming back to the tab would reload every page already loaded, one after another.
    refetchOnWindowFocus: false,
    retry: (failures, error) =>
      !(error instanceof SessionEndedError) &&
      !(error instanceof AuditLoadError && error.status < 500) &&
      failures < 1,
  });
}

class AuditLoadError extends Error {
  constructor(readonly status: number) {
    super(`The audit log failed to load: ${status}`);
    this.name = 'AuditLoadError';
  }
}

const tenantPattern = /^(platform|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$/i;

/** The tenant filter's problem, if it has one. */
export function tenantProblem(tenant: string): string | undefined {
  return tenant && !tenantPattern.test(tenant)
    ? 'Give a tenant id, or platform for platform-only events.'
    : undefined;
}

export function PlatformAuditPage() {
  const [filters, setFilters] = useState<Filters>({});
  // Bumped when the filters change from outside the form, so it shows them; Filter itself keeps the form and its focus.
  const [formKey, setFormKey] = useState(0);
  const [tenantError, setTenantError] = useState<string | undefined>();
  const log = useInfiniteQuery(platformAuditQuery(filters));
  const session = useQuery(platformSessionQuery());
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

  function apply(next: Filters) {
    setAnnouncement('');
    setTenantError(undefined);
    setFilters(next);
  }

  // The button that changed the filters goes away with the old list, so the page heading takes focus.
  const heading = useRef<HTMLHeadingElement>(null);

  function replace(next: Filters) {
    apply(next);
    setFormKey((key) => key + 1);
    heading.current?.focus();
  }

  return (
    <div className="flex max-w-4xl flex-col gap-6">
      <div>
        <PageTitle>Audit log · Admin</PageTitle>
        <h1 ref={heading} tabIndex={-1} className="text-3xl font-semibold outline-none">
          Audit log
        </h1>
        <p className="text-muted-foreground mt-1">
          Every restaurant&rsquo;s entries and the platform&rsquo;s own, newest first.
        </p>
      </div>
      {session.data?.isDemo === false ? <VerifyChains /> : null}
      <AuditFilters
        key={formKey}
        applied={filters}
        onApply={(values, form) => {
          const field = form.get('tenant');
          const typed = typeof field === 'string' ? field.trim() : '';
          const tenant = typed.toLowerCase() === 'platform' ? 'platform' : typed;
          const problem = tenantProblem(tenant);
          setTenantError(problem);
          if (problem) {
            const input = document.querySelector<HTMLInputElement>('input[name="tenant"]');
            if (input) {
              refocus(input);
            }
            return;
          }

          apply({
            ...values,
            ...(tenant ? { tenant } : {}),
            ...(filters.supportSessionId ? { supportSessionId: filters.supportSessionId } : {}),
          });
        }}
      >
        <TenantFilter defaultValue={filters.tenant} error={tenantError} />
      </AuditFilters>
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
          {log.error instanceof AuditLoadError && log.error.status === 400
            ? 'Those filters weren’t accepted. Change them and try again.'
            : 'The audit log didn’t load. Try again.'}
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

function TenantFilter({
  defaultValue,
  error,
}: {
  defaultValue: string | undefined;
  error: string | undefined;
}) {
  return (
    <Field.Root error={error}>
      <Field.Label>Tenant</Field.Label>
      <Field.Control
        name="tenant"
        placeholder="A tenant id, or platform"
        defaultValue={defaultValue}
      />
      <Field.Error />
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
        if (data.breaks.length === 0) {
          status.current?.focus();
        }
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
        {result && result.breaks.length === 0
          ? 'Every audit chain in the main database checks out. A restaurant with its own database is checked there every night.'
          : ''}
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
