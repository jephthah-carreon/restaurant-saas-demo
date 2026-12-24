import { StorefrontMessage } from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { useEffect } from 'react';
import { readOrNull, storefront } from '../../shared/api';
import { LoadProblem, Loading } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { forgetTable, saveTable } from './table-store';

/** Where the QR code on a table leads: its store's menu, with the order fixed to that table. */
export function TablePage({ token }: { token: string }) {
  const navigate = useNavigate();
  const { data, errorUpdateCount, isFetching, refetch } = useQuery({
    queryKey: ['table', token],
    queryFn: async () =>
      readOrNull(await storefront.POST('/api/storefront/tables/lookup', { body: { token } })),
    gcTime: 0,
  });

  useEffect(() => {
    if (data) {
      const { storeSlug, name } = data;
      saveTable({ storeSlug, name, token });
      // In place of this page, so Back doesn't scan again and the token isn't left in the address.
      void navigate({ to: '/$storeSlug', params: { storeSlug }, replace: true });
    }
  }, [data, navigate, token]);

  if (data === null) {
    return <NoTable />;
  }

  return data === undefined && errorUpdateCount > 0 ? (
    <LoadProblem retrying={isFetching} onRetry={() => void refetch()} />
  ) : (
    <Loading />
  );
}

export function NoTable() {
  return (
    <StorefrontMessage title="This table code doesn’t work" titleRef={focusAfterMove}>
      <title>Table not found</title>
      <p>It may have been replaced. Scan the code on your table again, or ask the staff.</p>
      <Link to="/" onClick={forgetTable}>
        Order without a table
      </Link>
    </StorefrontMessage>
  );
}
