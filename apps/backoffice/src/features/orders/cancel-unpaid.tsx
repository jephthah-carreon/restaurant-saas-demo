import { Banner } from '@demo/ui/banner';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { useWrite } from '../../shared/use-write';
import { orderQuery, ordersKey, type Order } from './orders-query';

/** Cancels an order that nobody has paid yet. A paid one is cancelled by giving its money back. */
export function CancelUnpaid({ order }: { order: Order }) {
  const { id, storeId, number, status, nextStatuses, canChange } = order;
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ordersKey(storeId) });
  const { run, busy, message } = useWrite({ onRefused: () => void refresh() });
  const [said, setSaid] = useState('');
  const outcome = useRef<HTMLParagraphElement>(null);
  const canCancel =
    canChange && status === 'awaitingPayment' && nextStatuses.some((next) => next === 'cancelled');

  async function cancel() {
    const result = await run(
      () =>
        backoffice.POST('/api/backoffice/stores/{storeId}/orders/{orderId}/status', {
          params: { path: { storeId, orderId: id } },
          body: { status: 'cancelled', expectedStatus: 'awaitingPayment' },
        }),
      "Couldn't cancel the order. Try again.",
    );
    if (result?.data) {
      queryClient.setQueryData(orderQuery(storeId, id, result.data.etag).queryKey, result.data);
      await refresh();
      setSaid(`Order ${number} is cancelled. Nothing was charged.`);
      // The button is gone, and the focus would go with it.
      outcome.current?.focus();
    }
  }

  return (
    <>
      <p ref={outcome} role="status" tabIndex={-1} className="text-sm font-medium outline-none">
        {said}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {canCancel ? (
        <ConfirmButton
          title={`Cancel order ${number}?`}
          description="The customer can't pay for it any more. This can't be undone."
          keep="Keep it"
          onConfirm={() => void cancel()}
          disabled={busy}
          className="self-start"
        >
          Cancel order
        </ConfirmButton>
      ) : null}
    </>
  );
}
