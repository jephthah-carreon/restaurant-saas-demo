import { ChoiceGroup } from '@demo/ui/storefront';
import { useState, type ReactNode } from 'react';
import { read, storefront } from '../../shared/api';
import { PaymentContext, type PaymentResult } from './payment';

const cards = [
  { id: 'approved', name: 'A card that is approved', note: '•••• 4242', disabled: false },
  { id: 'declined', name: 'A card that is declined', note: '•••• 0002', disabled: false },
];

const states = {
  pending: 'open',
  processing: 'processing',
  mismatched: 'processing',
  // Paid too late: the money goes back by itself.
  unused: 'cancelled',
  succeeded: 'paid',
  cancelled: 'cancelled',
} as const;

/** Takes payments with the API's test provider: made-up cards and no money. */
export function TestPaymentProvider({
  storeSlug,
  children,
}: {
  storeSlug: string;
  children: ReactNode;
}) {
  const [card, setCard] = useState('approved');

  async function ask(clientSecret: string, approve: boolean | null): Promise<PaymentResult> {
    const { state } = read(
      await storefront.POST('/api/storefront/{storeSlug}/test-payments', {
        params: { path: { storeSlug } },
        body: { clientSecret, approve },
      }),
    );
    return { state: states[state] };
  }

  return (
    <PaymentContext
      value={{
        state: { status: 'ready' },
        actions: {
          validate: () => Promise.resolve(null),
          pay: (clientSecret) => ask(clientSecret, card === 'approved'),
          check: (clientSecret) => ask(clientSecret, null),
          reload: () => {},
        },
        meta: {
          fields: (
            <ChoiceGroup
              legend="Test card"
              hint="This is a demo. No money is taken."
              single
              none={false}
              full={false}
              options={cards}
              value={[card]}
              onChange={([id]) => setCard(id ?? card)}
            />
          ),
        },
      }}
    >
      {children}
    </PaymentContext>
  );
}
