import type { PlatformSchemas } from '@demo/api-client/platform';
import { queryOptions } from '@tanstack/react-query';
import { platform, SessionEndedError } from '../../shared/api';

export type VisitorRestaurant = Omit<PlatformSchemas['VisitorRestaurantResponse'], 'endsAt'> & {
  endsAt: string;
};

export type VisitorRestaurantStatus = Omit<
  PlatformSchemas['VisitorRestaurantStatusResponse'],
  'restaurant'
> & { restaurant: VisitorRestaurant | null };

/** The demo admin's own restaurant, and how many places are free. */
export function visitorRestaurantQuery() {
  return queryOptions({
    queryKey: ['platform', 'visitor-restaurant'] as const,
    queryFn: async (): Promise<VisitorRestaurantStatus> => {
      const { data, response } = await platform.GET('/api/platform/visitor-restaurant');
      if (response.status === 401) {
        throw new SessionEndedError();
      }

      if (!data) {
        throw new Error(`Your restaurant failed to load: ${response.status}`);
      }

      return data as VisitorRestaurantStatus;
    },
  });
}
