import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { CheckoutSection, StorefrontPage, StorefrontTitle } from '@demo/ui/storefront';
import { useEffect, useEffectEvent, useRef, useState, type SubmitEvent } from 'react';
import { usePayment, type PaymentResult } from '../../lib/payments/payment';
import { PaymentForm, PaymentProvider, type PaymentSetup } from '../../lib/payments/payment-form';
import { focusNow } from '../../shared/title-focus';
import type { TrackedOrder } from '../order/order-query';
import { OrderSummary } from '../order/order-summary';
import { askPayment, forgetSecret, type PlacedOrder } from './placed-order';
import { lostWhilePaying, notPaidMessage } from './use-place-order';

interface Outcome {
  /** The order is paid or on its way to it, or can't be paid any more. */
  onEnd: (order: PlacedOrder, result: PaymentResult) => void;
  /** The answer was lost, so the order may be paid. */
  onUnsure: (order: PlacedOrder) => void;
}

/** Pays an order as it stands: one that the store made cheaper, which a new order from the cart wouldn't be. */
export function PayOrder({
  storeSlug,
  payment,
  placed,
  order,
  isChecking,
  onChange,
  ...outcome
}: Outcome & {
  storeSlug: string;
  payment: PaymentSetup;
  placed: PlacedOrder;
  order: TrackedOrder;
  /** Whether the page is finding out if the order was paid. */
  isChecking: boolean;
  /** Goes back to the cart; left out when there is nothing in it. */
  onChange: (() => void) | undefined;
}) {
  const { number, status, staffDiscount, total, store, restaurantName } = order;
  const title = `Pay order ${number}`;
  const end = useEffectEvent((state: PaymentResult['state']) => outcome.onEnd(placed, { state }));
  useEffect(() => {
    if (status !== 'awaitingPayment') {
      end(status === 'cancelled' || status === 'expired' ? 'cancelled' : 'paid');
    }
  }, [status]);

  return (
    <StorefrontPage restaurant={restaurantName} aside={null}>
      <title>{`${title} · ${store.name}`}</title>
      <StorefrontTitle title={title} titleRef={focusNow}>
        <p>{store.name}</p>
      </StorefrontTitle>
      <p role="status">
        {`The store took ${formatMoney(staffDiscount)} off this order. You now pay ${formatMoney(total)}.`}
      </p>
      <CheckoutSection title="Your order">
        <OrderSummary order={order} note="You pay when you tap the button." />
      </CheckoutSection>
      <PaymentProvider storeSlug={storeSlug} payment={payment} total={total}>
        <Pay
          storeSlug={storeSlug}
          placed={placed}
          order={order}
          isChecking={isChecking}
          {...outcome}
        />
      </PaymentProvider>
      {onChange ? (
        <div className="flex max-w-xl flex-col items-start gap-2">
          <Button variant="secondary" onClick={onChange}>
            Change the order
          </Button>
          <p>
            The discount is for this order only. A changed one is a new order without it. Anything
            you added to your cart since isn&rsquo;t in this order.
          </p>
        </div>
      ) : null}
    </StorefrontPage>
  );
}

function Pay({
  storeSlug,
  placed,
  order: { number, total },
  isChecking,
  onEnd,
  onUnsure,
}: Outcome & { storeSlug: string; placed: PlacedOrder; order: TrackedOrder; isChecking: boolean }) {
  const { state, actions } = usePayment();
  const [problem, setProblem] = useState<string | null>(null);
  const [isUnsure, setIsUnsure] = useState(false);
  const [isPaying, setIsPaying] = useState(false);
  const isBusy = useRef(false);
  const canPay = state.status === 'ready' && !isPaying;

  async function pay() {
    const wrong = await actions.validate();
    if (wrong) {
      setProblem(wrong);
      return;
    }

    try {
      // The store can have changed the price since this page last asked, and then an earlier payment is gone.
      forgetSecret(placed);
      const result = await askPayment(storeSlug, placed, actions.pay);
      if (result.state === 'open') {
        setProblem(notPaidMessage(result));
      } else {
        onEnd(placed, result);
      }
    } catch {
      onUnsure(placed);
      setIsUnsure(true);
    }
  }

  function submit(event: SubmitEvent) {
    event.preventDefault();
    // A second tap can come before the button shows that the first one counts.
    if (!canPay || isBusy.current) {
      return;
    }

    isBusy.current = true;
    setIsPaying(true);
    setProblem(null);
    setIsUnsure(false);
    void pay().finally(() => {
      isBusy.current = false;
      setIsPaying(false);
    });
  }

  return (
    <form noValidate onSubmit={submit} className="flex max-w-xl flex-col gap-8">
      <CheckoutSection title="Payment">
        <PaymentForm />
      </CheckoutSection>
      {problem ? <Banner.Danger>{problem}</Banner.Danger> : null}
      {isUnsure && isChecking ? <Banner.Danger>{lostWhilePaying}</Banner.Danger> : null}
      {isUnsure && !isChecking ? (
        <Banner.Info>{`Order ${number} isn’t paid, and nothing was charged for it.`}</Banner.Info>
      ) : null}
      <Button type="submit" disabled={!canPay} focusableWhenDisabled className="h-12 w-full">
        {isPaying ? 'Paying…' : `Pay ${formatMoney(total)}`}
      </Button>
    </form>
  );
}
