import type { StorefrontSchemas } from '@demo/api-client/storefront';
import { Button } from '@demo/ui/button';
import type { Money } from '@demo/ui/money';
import type { ReactNode } from 'react';
import { usePayment } from './payment';
import { StripePaymentProvider } from './stripe-payment';
import { TestPaymentProvider } from './test-payment';

export type PaymentSetup = StorefrontSchemas['CheckoutPaymentResponse'];

/** The store's payment provider, for the form and the button that pays with it. */
export function PaymentProvider({
  storeSlug,
  payment: { provider, publicKey, wallets },
  total,
  children,
}: {
  storeSlug: string;
  payment: PaymentSetup;
  total: Money;
  children: ReactNode;
}) {
  return provider === 'stripe' && publicKey ? (
    <StripePaymentProvider publicKey={publicKey} wallets={wallets} total={total}>
      {children}
    </StripePaymentProvider>
  ) : (
    <TestPaymentProvider storeSlug={storeSlug}>{children}</TestPaymentProvider>
  );
}

export function PaymentForm() {
  const { state, actions, meta } = usePayment();
  switch (state.status) {
    case 'loading':
      return <p>Loading the payment form…</p>;
    case 'failed':
      return (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>The payment form didn&rsquo;t load.</p>
          <Button variant="secondary" onClick={actions.reload}>
            Try again
          </Button>
        </div>
      );
    case 'ready':
      return meta.fields;
  }
}
