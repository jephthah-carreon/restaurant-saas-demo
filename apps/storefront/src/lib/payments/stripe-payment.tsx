import type { Money } from '@demo/ui/money';
import type {
  PaymentIntent,
  Stripe,
  StripeElements,
  StripePaymentElement,
} from '@stripe/stripe-js';
import { loadStripe } from '@stripe/stripe-js/pure';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { PaymentContext, type PaymentResult } from './payment';

interface Client {
  stripe: Stripe;
  elements: StripeElements;
  element: StripePaymentElement;
}

function resultOf(intent: PaymentIntent, message?: string): PaymentResult {
  switch (intent.status) {
    case 'succeeded':
      return { state: 'paid' };
    case 'processing':
      return { state: 'processing' };
    case 'canceled':
      return { state: 'cancelled' };
    default:
      return { state: 'open', message };
  }
}

async function ask(stripe: Stripe, clientSecret: string, message?: string) {
  const { paymentIntent, error } = await stripe.retrievePaymentIntent(clientSecret);
  if (!paymentIntent) {
    throw new Error(error.message ?? 'Stripe gave no payment.');
  }

  return resultOf(paymentIntent, message);
}

const noWallets = { wallets: { applePay: 'never', googlePay: 'never', link: 'never' } } as const;

/** Takes payments with Stripe's own fields, which show before there is an order to pay (D10.3 (1)). */
export function StripePaymentProvider({
  publicKey,
  wallets,
  total,
  children,
}: {
  publicKey: string;
  wallets: boolean;
  total: Money;
  children: ReactNode;
}) {
  const [attempt, setAttempt] = useState(1);
  const [client, setClient] = useState<Client | 'failed' | null>(null);
  const { amount, currency } = total;
  const latest = useRef({ amount, currency: currency.toLowerCase() });

  useEffect(() => {
    let left = false;
    loadStripe(publicKey)
      .then((stripe) => {
        if (left || !stripe) {
          return;
        }

        const elements = stripe.elements({ mode: 'payment', ...latest.current });
        const element = elements.create('payment', wallets ? {} : noWallets);
        element.on('loaderror', () => setClient('failed'));
        setClient({ stripe, elements, element });
      })
      .catch(() => {
        if (!left) {
          setClient('failed');
        }
      });
    return () => {
      left = true;
    };
  }, [publicKey, wallets, attempt]);

  const ready = client === 'failed' ? null : client;
  useEffect(() => {
    if (amount > 0) {
      latest.current.amount = amount;
      void ready?.elements.update({ amount });
    }
  }, [ready, amount]);

  function loaded() {
    if (!ready) {
      throw new Error('Stripe is not loaded.');
    }

    return ready;
  }

  return (
    <PaymentContext
      value={{
        state: { status: client === 'failed' ? 'failed' : client ? 'ready' : 'loading' },
        actions: {
          validate: async () => {
            const { error } = await loaded().elements.submit();
            return error ? (error.message ?? 'Check your payment details.') : null;
          },
          pay: async (clientSecret) => {
            const { stripe, elements } = loaded();
            const { paymentIntent, error } = await stripe.confirmPayment({
              elements,
              clientSecret,
              // Some ways to pay leave the page; it finds the order again when they come back.
              confirmParams: { return_url: window.location.origin + window.location.pathname },
              redirect: 'if_required',
            });
            const intent = paymentIntent ?? error.payment_intent;
            return intent
              ? resultOf(intent, error?.message)
              : ask(stripe, clientSecret, error?.message);
          },
          check: (clientSecret) => ask(loaded().stripe, clientSecret),
          reload: () => {
            setClient(null);
            setAttempt(attempt + 1);
          },
        },
        meta: {
          fields: ready ? (
            <>
              {publicKey.startsWith('pk_test_') ? (
                <p className="text-muted-foreground text-sm">
                  This is a demo. Pay with the test card 4242 4242 4242 4242, or 4000 0000 0000 0002
                  to see a decline, with any later date and any code.
                </p>
              ) : null}
              <StripeFields element={ready.element} />
            </>
          ) : null,
        },
      }}
    >
      {children}
    </PaymentContext>
  );
}

function StripeFields({ element }: { element: StripePaymentElement }) {
  const place = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (place.current) {
      element.mount(place.current);
    }

    return () => {
      element.unmount();
    };
  }, [element]);
  return <div ref={place} />;
}
