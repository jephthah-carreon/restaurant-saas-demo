import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { queryOptions } from '@tanstack/react-query';
import { backoffice, read } from '../../shared/api';

export type Notice = BackofficeSchemas['NoticeResponse'];

export function noticesQuery() {
  return queryOptions({
    queryKey: ['notices'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/notices')).notices,
  });
}
