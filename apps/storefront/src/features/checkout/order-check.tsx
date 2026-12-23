import { useQuery } from '@tanstack/react-query';
import { useEffect, useEffectEvent } from 'react';
import { usePayment, type PaymentResult } from '../../lib/payments/payment';
import { PaymentProvider, type PaymentSetup } from '../../lib/payments/payment-form';
import { secretOf, type PlacedOrder } from './placed-order';

interface Check {
  storeSlug: string;
  order: PlacedOrder;
  onResult: (order: PlacedOrder, result: PaymentResult) => void;
}

/**
 * Asks where the payment of an order is until the provider knows: one that the page lost sight of, or a slow one. It
 * doesn't need the form, so a customer who paid finds out even when the store has closed since.
 */
export function OrderCheck({ payment, ...check }: Check & { payment: PaymentSetup }) {
  return (
    <PaymentProvider storeSlug={check.storeSlug} payment={payment} total={check.order.total}>
      <Asking {...check} />
    </PaymentProvider>
  );
}

function Asking({ storeSlug, order, onResult }: Check) {
  const { state, actions } = usePayment();
  const { data } = useQuery({
    queryKey: ['payment', storeSlug, order.token],
    queryFn: async () => actions.check(await secretOf(storeSlug, order)),
    enabled: state.status === 'ready',
    retry: false,
    staleTime: 0,
    gcTime: 0,
    refetchInterval: ({ state: { data, status } }) =>
      status === 'error' || data?.state === 'processing' ? 5_000 : false,
  });
  const tell = useEffectEvent((result: PaymentResult) => onResult(order, result));
  useEffect(() => {
    if (data) {
      tell(data);
    }
  }, [data]);
  return null;
}
