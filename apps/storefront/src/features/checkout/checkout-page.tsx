import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { StorefrontPage, StorefrontTitle } from '@demo/ui/storefront';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, Navigate } from '@tanstack/react-router';
import { useEffect, useEffectEvent, useState, type ComponentProps } from 'react';
import type { PaymentResult } from '../../lib/payments/payment';
import { LoadProblem, Loading, NoStore } from '../../shared/load-problem';
import { focusAfterMove, focusNow } from '../../shared/title-focus';
import { useSettled } from '../../shared/use-settled';
import { restoreCart, takeOrdered, useCart, type CartLine } from '../cart/cart-store';
import { quoteQuery, type OrderType, type Quote, type Tip } from '../cart/quote-query';
import { firstType, menuQuery, type StorefrontMenu } from '../menu/menu-query';
import { openingText } from '../menu/opening';
import { orderQuery } from '../order/order-query';
import { useLiveOrder } from '../order/use-live-order';
import { readTable } from '../table/table-store';
import { CheckoutForm } from './checkout-form';
import { checkoutQuery, type CheckoutOptions } from './checkout-query';
import { appliedCode, noPromo } from './promo-code-field';
import { PaymentProvider } from '../../lib/payments/payment-form';
import { OrderCheck } from './order-check';
import { PayOrder } from './pay-order';
import {
  forgetOrder,
  openOrder,
  readOrder,
  updateOrder,
  watchOrder,
  type PlacedOrder,
} from './placed-order';

/** Where a customer says how they get their order, and pays for it. */
export function CheckoutPage({ storeSlug }: { storeSlug: string }) {
  const menu = useQuery(menuQuery(storeSlug));
  const options = useQuery(checkoutQuery(storeSlug));
  if (menu.data === null || options.data === null) {
    return <NoStore />;
  }

  if (menu.data === undefined || options.data === undefined) {
    return menu.errorUpdateCount + options.errorUpdateCount > 0 ? (
      <LoadProblem
        retrying={menu.isFetching || options.isFetching}
        onRetry={() => {
          void menu.refetch();
          void options.refetch();
        }}
      />
    ) : (
      <Loading />
    );
  }

  return <StoreCheckout menu={menu.data} options={options.data} />;
}

function StoreCheckout({ menu, options }: { menu: StorefrontMenu; options: CheckoutOptions }) {
  const { store, restaurantName } = menu;
  const { slug } = store;
  const lines = useCart(slug);
  const [order, setOrder] = useState(() => readOrder(slug));
  /** The order this page saw paid, or on its way to it, which it shows even with something left in the cart. */
  const [ended, setEnded] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const queryClient = useQueryClient();
  /** The order that still waits to be paid. The store can make it cheaper. */
  const [unpaid, setUnpaid] = useState(() => openOrder(slug));
  /** The unpaid order whose discount the customer leaves, to change what they order. */
  const [left, setLeft] = useState<string | null>(null);
  const tracked = useQuery({ ...orderQuery(unpaid?.token ?? ''), enabled: unpaid !== null });
  useLiveOrder(unpaid?.token ?? '', unpaid !== null);
  const cheaper =
    unpaid && tracked.data && tracked.data.staffDiscount.amount > 0 ? tracked.data : null;

  const readAgain = useEffectEvent(() => {
    const kept = readOrder(slug);
    if (kept && kept.state !== 'open') {
      // The order's own page starts from where the order is now.
      queryClient.removeQueries({ queryKey: orderQuery(kept.token).queryKey });
    }

    if (
      kept &&
      kept.state !== 'open' &&
      [order, unpaid].some((mine) => mine?.state === 'open' && mine.token === kept.token)
    ) {
      // Paid after all, so nothing here may go on asking for its money.
      setEnded(kept.token);
    }

    // Another order doesn't end the questions about this page's own, and an unpaid one is the other tab's to ask about.
    const isAsking = order !== null && order.state !== 'paid' && order.token !== kept?.token;
    if (!isAsking) {
      setOrder(kept?.state === 'open' && order?.token !== kept.token ? null : kept);
    }

    setUnpaid(openOrder(slug));
    setNotice(null);
  });
  useEffect(() => watchOrder(slug, readAgain), [slug]);

  function onResult(paid: PlacedOrder, { state }: PaymentResult) {
    // The same news can come twice, also in another tab: only the one that finds the order unchanged moves its dishes.
    const kept = readOrder(slug);
    const last = kept?.token === paid.token ? kept.state : null;
    if (state === 'paid' || state === 'processing') {
      const ordered = paid.cart ?? lines;
      const settled = { ...paid, state, cart: state === 'processing' ? ordered : undefined };
      updateOrder(slug, settled);
      setOrder(settled);
      setUnpaid(null);
      // The order's own page starts from where the order is now.
      queryClient.removeQueries({ queryKey: orderQuery(paid.token).queryKey });
      setNotice(null);
      if (last === 'open') {
        takeOrdered(slug, ordered);
      }

      if (paid.state === 'open') {
        setEnded(paid.token);
      }

      return;
    }

    const open = { ...paid, state: 'open' } as const;
    if (state === 'cancelled') {
      forgetOrder(slug, paid);
      setUnpaid(null);
    } else {
      updateOrder(slug, open);
      setUnpaid(open);
      void queryClient.invalidateQueries({ queryKey: orderQuery(open.token).queryKey });
    }

    // The order that took its place in another tab may be paid by now.
    setOrder(kept && kept.token !== paid.token && kept.state !== 'open' ? kept : null);
    if (last === 'processing') {
      restoreCart(slug, paid.cart ?? []);
    }
  }

  /** For an order that this page didn't just try to pay from the cart, so where it is needs saying. */
  function onEnd(checked: PlacedOrder, result: PaymentResult) {
    onResult(checked, result);
    if (result.state === 'open' || result.state === 'cancelled') {
      setNotice(`Order ${checked.number} isn’t paid, and nothing was charged for it.`);
    } else if (result.state === 'paid') {
      setNotice(`Order ${checked.number} is paid.`);
    }
  }

  const check =
    options.payment && order && order.state !== 'paid' ? (
      <OrderCheck
        key={order.token}
        storeSlug={slug}
        payment={options.payment}
        order={order}
        onResult={onEnd}
      />
    ) : null;

  const isShown = lines.length === 0 || (order !== null && order.token === ended);
  if (isShown && order?.state === 'paid') {
    return <Navigate to="/orders" hash={`token=${order.token}`} replace />;
  }

  if (isShown && order?.state === 'processing') {
    return (
      <>
        {check}
        <OrderProcessing menu={menu} order={order} />
      </>
    );
  }

  if (options.payment && unpaid && cheaper && left !== unpaid.token) {
    return (
      <>
        {check}
        <PayOrder
          key={unpaid.token}
          storeSlug={slug}
          payment={options.payment}
          placed={unpaid}
          order={cheaper}
          isChecking={check !== null}
          onEnd={onEnd}
          onUnsure={setOrder}
          onChange={lines.length > 0 ? () => setLeft(unpaid.token) : undefined}
        />
      </>
    );
  }

  return (
    <>
      {check}
      <StorefrontPage
        restaurant={restaurantName}
        aside={
          <Link to="/$storeSlug/cart" params={{ storeSlug: slug }}>
            Back to the cart
          </Link>
        }
      >
        <title>{`Checkout · ${store.name}`}</title>
        <StorefrontTitle title="Checkout" titleRef={cheaper ? focusNow : focusAfterMove}>
          <p>{store.name}</p>
        </StorefrontTitle>
        {cheaper?.status === 'awaitingPayment' ? (
          <Banner.Info>
            <p>
              {`The store took ${formatMoney(cheaper.staffDiscount)} off order ${cheaper.number}. A new order doesn’t have that discount.`}
            </p>
            <Button variant="secondary" onClick={() => setLeft(null)}>
              {`Pay order ${cheaper.number}`}
            </Button>
          </Banner.Info>
        ) : order?.state === 'processing' ? (
          <Banner.Info>
            {`Your payment for order ${order.number} is still being processed. You don’t need to pay for it again.`}
          </Banner.Info>
        ) : notice ? (
          <Banner.Info>{notice}</Banner.Info>
        ) : null}
        {lines.length > 0 ? (
          <Checkout
            menu={menu}
            options={options}
            lines={lines}
            isChecking={check !== null}
            outcome={{ onResult, onUnsure: setOrder }}
          />
        ) : (
          <p>Your cart is empty.</p>
        )}
      </StorefrontPage>
    </>
  );
}

function Checkout({
  menu,
  options,
  lines,
  isChecking,
  outcome,
}: {
  menu: StorefrontMenu;
  options: CheckoutOptions;
  lines: CartLine[];
  isChecking: boolean;
  outcome: ComponentProps<typeof CheckoutForm>['outcome'];
}) {
  const { store } = menu;
  // Kept while the page is open, so the end of the visit doesn't take the form away.
  const [table] = useState(() => readTable(store.slug));
  const [orderType, setOrderType] = useState<OrderType>(() => firstType(menu, table));
  const [tip, setTip] = useState<Tip | null>(null);
  const [promo, setPromo] = useState(noPromo);
  const extras = { tip, promoCode: appliedCode(promo) };
  // A tip is typed a digit at a time; only the last is priced.
  const isSettled = useSettled(tip) === tip;
  const {
    data: priced,
    errorUpdateCount,
    isError,
    isFetching,
    isPlaceholderData,
    refetch,
  } = useQuery({
    ...quoteQuery(store.slug, orderType, lines, extras),
    enabled: isSettled,
  });
  // The last price stays when the next can't be had, or the form would go with all that was typed in it.
  const [lastPriced, setLastPriced] = useState(priced);
  if (priced && priced !== lastPriced) {
    setLastPriced(priced);
  }

  const data = priced ?? lastPriced;
  const [isStarted, setIsStarted] = useState(false);
  if (!isStarted && data?.quote.canBePlaced) {
    // From here on the form stays, whatever happens to the store or its dishes.
    setIsStarted(true);
  }

  if (tip && data?.quote.tipPercentages.length === 0) {
    // The store stopped taking tips.
    setTip(null);
  }

  const retry = <RetryPrices isFetching={isFetching} onRetry={() => void refetch()} />;
  if (!data) {
    return errorUpdateCount > 0 ? retry : <p>Getting prices…</p>;
  }

  const { quote } = data;
  const blocked = quote.canBePlaced ? null : <Blocked menu={menu} quote={quote} type={orderType} />;
  if (blocked && !isStarted) {
    return blocked;
  }

  if (!options.payment) {
    return (
      <Banner.Warning>
        {store.name} can&rsquo;t take payments right now. Your cart is kept. Try again later.
      </Banner.Warning>
    );
  }

  const isUpdating = !isSettled || isPlaceholderData || !priced;
  const isFree = quote.total.amount === 0;
  return (
    <>
      {options.sample ? (
        <Banner.Info>
          <p>
            Demo: don&rsquo;t enter real details.{' '}
            {options.takesOwnDetails
              ? 'These are made up; change them if you like.'
              : 'Other visitors see the orders here, so it takes only these made-up ones.'}
          </p>
        </Banner.Info>
      ) : null}
      <PaymentProvider storeSlug={store.slug} payment={options.payment} total={quote.total}>
        <CheckoutForm
          menu={menu}
          table={table}
          options={options}
          lines={lines}
          quote={quote}
          orderType={orderType}
          onOrderType={setOrderType}
          tip={tip}
          onTip={setTip}
          promo={promo}
          onPromo={setPromo}
          isUpdating={isUpdating}
          canPay={!blocked && !isUpdating && !isFree}
          notice={blocked ?? (isError ? retry : isFree ? <NothingToPay quote={quote} /> : null)}
          isChecking={isChecking}
          outcome={outcome}
        />
      </PaymentProvider>
    </>
  );
}

function RetryPrices({ isFetching, onRetry }: { isFetching: boolean; onRetry: () => void }) {
  return (
    <Banner.Danger>
      <p>The price didn&rsquo;t load. Your cart is kept.</p>
      <Button variant="secondary" disabled={isFetching} focusableWhenDisabled onClick={onRetry}>
        Try again
      </Button>
    </Banner.Danger>
  );
}

function NothingToPay({ quote: { promo } }: { quote: Quote }) {
  return (
    <Banner.Warning>
      <p>
        {promo
          ? 'This code leaves nothing to pay, and orders here are paid by card. Add something, or remove the code.'
          : 'There is nothing to pay, and orders here are paid by card. Add something to your cart.'}
      </p>
    </Banner.Warning>
  );
}

const typeNames: Record<OrderType, string> = {
  pickup: 'pickup',
  delivery: 'delivery',
  dineIn: 'dine-in',
};

/** What stops the order, and what to do about it. */
function Blocked({
  menu: { store },
  quote: { lines, problems },
  type,
}: {
  menu: StorefrontMenu;
  quote: Quote;
  type: OrderType;
}) {
  const inCart = lines.some(({ problem }) => problem !== null) || problems.includes('cartTooLarge');
  return (
    <Banner.Warning>
      {problems.includes('storeClosed') ? (
        <p>
          {store.isOpen
            ? 'The store has just closed. Your cart is kept.'
            : `${openingText(store)}. You can order when the store opens. Your cart is kept until then.`}
        </p>
      ) : null}
      {problems.includes('orderTypeOff') ? (
        <p>{`This store isn’t taking ${typeNames[type]} orders right now.`}</p>
      ) : null}
      {problems.includes('tipNotOffered') ? (
        <p>This store doesn&rsquo;t take that tip. Choose another.</p>
      ) : null}
      {problems.includes('promoCodeNotUsable') ? (
        <p>Remove the promo code to order without it.</p>
      ) : null}
      {inCart ? (
        <>
          <p>
            {problems.includes('cartTooLarge')
              ? 'This is more than one online order can have.'
              : 'Something in your cart can’t be ordered now.'}
          </p>
          <Link to="/$storeSlug/cart" params={{ storeSlug: store.slug }} className="underline">
            Change your cart
          </Link>
        </>
      ) : null}
    </Banner.Warning>
  );
}

function OrderProcessing({
  menu: { store, restaurantName },
  order: { number, total },
}: {
  menu: StorefrontMenu;
  order: PlacedOrder;
}) {
  const title = `Order ${number} is waiting for your payment`;
  return (
    <StorefrontPage
      restaurant={restaurantName}
      aside={
        <Link to="/$storeSlug" params={{ storeSlug: store.slug }}>
          Back to the menu
        </Link>
      }
    >
      <title>{`${title} · ${store.name}`}</title>
      <StorefrontTitle title={title} titleRef={(element) => element?.focus()}>
        <p>{store.name}</p>
      </StorefrontTitle>
      <p>
        {`Your payment of ${formatMoney(total)} is still being processed. The store starts when it arrives. You don’t need to pay again.`}
      </p>
    </StorefrontPage>
  );
}
