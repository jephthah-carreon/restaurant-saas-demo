import { Banner } from '@demo/ui/banner';
import { useSuspenseQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { paymentsQuery } from './payments-query';
import { StorePaymentForm } from './store-payment-form';

/** The restaurant's payment account and the payment settings of each store you work in. */
export function PaymentsPage() {
  const { data } = useSuspenseQuery(paymentsQuery());
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');

  function announce(text: string) {
    setAnnouncement(text);
    status.current?.focus();
  }

  return (
    <div className="flex max-w-2xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Payments</h1>
      <Banner.Info>{data.notice}</Banner.Info>
      <p>
        Payments go through {data.account.provider} in {data.account.mode} mode, in {data.currency}.
      </p>
      {data.readOnlyReason ? <Banner.Info>{data.readOnlyReason}</Banner.Info> : null}
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {data.stores.map((store) => (
        <StorePaymentForm
          key={store.storeId}
          store={store}
          currency={data.currency}
          canChange={data.canChange}
          onSaved={announce}
        />
      ))}
    </div>
  );
}
