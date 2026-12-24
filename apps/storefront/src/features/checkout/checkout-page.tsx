import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { StorefrontPage, StorefrontTitle } from '@demo/ui/storefront';
import { useQuery } from '@tanstack/react-query';
import { Link, Navigate } from '@tanstack/react-router';
import { useState, type ComponentProps } from 'react';
import type { PaymentResult } from '../../lib/payments/payment';
import { LoadProblem, Loading, NoStore } from '../../shared/load-problem';
import { focusAfterMove } from '../../shared/title-focus';
import { useSettled } from '../../shared/use-settled';
import { clearCart, restoreCart, useCart, type CartLine } from '../cart/cart-store';
import { quoteQuery, type OrderType, type Quote, type Tip } from '../cart/quote-query';
import { firstType, menuQuery, type StorefrontMenu } from '../menu/menu-query';
import { openingText } from '../menu/opening';
import { readTable } from '../table/table-store';
import { CheckoutForm } from './checkout-form';
import { checkoutQuery, type CheckoutOptions } from './checkout-query';
import { appliedCode, noPromo } from './promo-code-field';
import { PaymentProvider } from '../../lib/payments/payment-form';
import { OrderCheck } from './order-check';
import { forgetOrder, readOrder, updateOrder, type PlacedOrder } from './placed-order';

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
  const [notice, setNotice] = useState<string | null>(null);

  function onResult(paid: PlacedOrder, { state }: PaymentResult) {
    if (state === 'paid' || state === 'processing') {
      const cart = state === 'processing' ? (paid.cart ?? lines) : undefined;
      const settled = { ...paid, state, cart };
      updateOrder(slug, settled);
      setOrder(settled);
      setNotice(null);
      if (paid.state === 'open') {
        clearCart(slug);
      }

      return;
    }

    const unpaid = { ...paid, state: 'open', cart: undefined } as const;
    if (state === 'cancelled') {
      forgetOrder(slug, paid);
    } else {
      updateOrder(slug, unpaid);
    }

    setOrder(null);
    if (paid.state === 'processing') {
      restoreCart(slug, paid.cart ?? []);
    }
  }

  const check =
    options.payment && order && order.state !== 'paid' ? (
      <OrderCheck
        key={order.token}
        storeSlug={slug}
        payment={options.payment}
        order={order}
        onResult={(checked, result) => {
          onResult(checked, result);
          if (result.state === 'open' || result.state === 'cancelled') {
            setNotice(`Order ${checked.number} isn’t paid, and nothing was charged for it.`);
          }
        }}
      />
    ) : null;

  if (lines.length === 0 && order?.state === 'paid') {
    return <Navigate to="/orders" hash={`token=${order.token}`} replace />;
  }

  if (lines.length === 0 && order?.state === 'processing') {
    return (
      <>
        {check}
        <OrderProcessing menu={menu} order={order} />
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
        <StorefrontTitle title="Checkout" titleRef={focusAfterMove}>
          <p>{store.name}</p>
        </StorefrontTitle>
        {notice ? <Banner.Info>{notice}</Banner.Info> : null}
        {lines.length > 0 ? (
          <Checkout
            menu={menu}
            options={options}
            lines={lines}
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
  outcome,
}: {
  menu: StorefrontMenu;
  options: CheckoutOptions;
  lines: CartLine[];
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
