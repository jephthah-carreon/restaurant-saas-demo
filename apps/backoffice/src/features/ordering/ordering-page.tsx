import { Banner } from '@demo/ui/banner';
import { useRef, useState } from 'react';
import { StorePage } from '../../shared/store-page';
import { OrderingForm } from './ordering-form';
import { orderingQuery, type StoreOrdering } from './ordering-query';

/** Which orders the store picked in the store switcher takes, and how fast it makes them. */
export function OrderingPage() {
  return (
    <StorePage
      heading="Ordering"
      prompt="Ordering is set store by store. Choose a store."
      query={orderingQuery}
    >
      {(ordering) => <StoreOrderingSettings ordering={ordering} />}
    </StorePage>
  );
}

function StoreOrderingSettings({ ordering }: { ordering: StoreOrdering }) {
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');

  return (
    <>
      <p>Changes apply to new orders. Orders already placed stay as they are.</p>
      {ordering.readOnlyReason ? <Banner.Info>{ordering.readOnlyReason}</Banner.Info> : null}
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {/* Someone who only looks sees each change; someone editing keeps what they typed. */}
      <OrderingForm
        key={ordering.canChange ? 'edit' : ordering.etag}
        ordering={ordering}
        onSaving={() => setAnnouncement('')}
        onSaved={() => {
          setAnnouncement('Ordering settings saved.');
          status.current?.focus();
        }}
      />
    </>
  );
}
