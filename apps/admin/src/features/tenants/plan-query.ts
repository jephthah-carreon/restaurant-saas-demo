import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type Plan = PlatformSchemas['PlanResponse'];
export type TenantPlan = PlatformSchemas['TenantPlanResponse'];

export function plansQuery() {
  return queryOptions({
    queryKey: ['platform', 'plans'] as const,
    staleTime: Infinity,
    queryFn: async (): Promise<Plan[]> => {
      const { data, response } = await platform.GET('/api/platform/plans');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The plans failed to load: ${response.status}`);
      }

      return data.plans;
    },
  });
}

/** The tenant's plan, use and features. Its etag is the tenant's, so a change to the tenant makes it stale. */
export function tenantPlanQuery(tenantId: string) {
  return queryOptions({
    queryKey: ['platform', 'tenants', tenantId, 'plan'] as const,
    queryFn: async (): Promise<TenantPlan> => {
      const { data, response } = await platform.GET('/api/platform/tenants/{tenantId}/plan', {
        params: { path: { tenantId } },
      });
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`The plan failed to load: ${response.status}`);
      }

      return data;
    },
  });
}
