import { createFileRoute } from '@tanstack/react-router';
import { PromoCodesPage } from '../../features/promo-codes/promo-codes-page';
import { promoCodesQuery } from '../../features/promo-codes/promo-codes-query';
import { requirePermission } from '../../shared/session';

export const Route = createFileRoute('/_app/promo-codes')({
  staticData: { crumb: 'Promo codes' },
  beforeLoad: requirePermission('discounts.manage'),
  loader: ({ context: { queryClient } }) => queryClient.ensureQueryData(promoCodesQuery()),
  component: PromoCodesPage,
});
