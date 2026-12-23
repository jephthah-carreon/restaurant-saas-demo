import { createContext, use, type ReactNode } from 'react';

/** Where a payment is. `open` can still be paid; `cancelled` never can. */
export interface PaymentResult {
  state: 'open' | 'processing' | 'paid' | 'cancelled';
  /** What the provider says about it, in the customer's language. */
  message?: string | undefined;
}

/** What every payment provider gives the page, whoever takes the payment. */
export interface Payment {
  state: { status: 'loading' | 'ready' | 'failed' };
  actions: {
    /** Checks what was typed; answers what is wrong with it. */
    validate: () => Promise<string | null>;
    /** Pays. It is safe to repeat: one payment is never made twice. Throws when the connection is lost. */
    pay: (clientSecret: string) => Promise<PaymentResult>;
    /** Asks where a payment is, without paying. */
    check: (clientSecret: string) => Promise<PaymentResult>;
    /** Loads a provider that failed to load again. */
    reload: () => void;
  };
  meta: { fields: ReactNode };
}

export const PaymentContext = createContext<Payment | null>(null);

export function usePayment() {
  const payment = use(PaymentContext);
  if (!payment) {
    throw new Error('usePayment must be inside a PaymentProvider.');
  }

  return payment;
}
