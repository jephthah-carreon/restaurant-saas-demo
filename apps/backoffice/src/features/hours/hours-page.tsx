import { Banner } from '@demo/ui/banner';
import { useRef, useState } from 'react';
import { StorePage } from '../../shared/store-page';
import { HoursForm } from './hours-form';
import { hoursQuery, type StoreHours } from './hours-query';

/** When the store picked in the store switcher is open, and when its trading day ends. */
export function HoursPage() {
  return (
    <StorePage
      heading="Opening hours"
      prompt="Hours are set store by store. Choose a store."
      query={hoursQuery}
    >
      {(hours) => <StoreWeek hours={hours} />}
    </StorePage>
  );
}

function StoreWeek({ hours }: { hours: StoreHours }) {
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');

  return (
    <>
      <p>
        {hours.isOpen ? 'Open now.' : 'Closed now.'} Times are in the store&rsquo;s time zone,{' '}
        {hours.timeZone}.
      </p>
      {hours.readOnlyReason ? <Banner.Info>{hours.readOnlyReason}</Banner.Info> : null}
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {/* Someone who only looks sees each change; someone editing keeps what they typed. */}
      <HoursForm
        key={hours.canChange ? 'edit' : hours.etag}
        hours={hours}
        onSaving={() => setAnnouncement('')}
        onSaved={() => {
          setAnnouncement('Opening hours saved.');
          status.current?.focus();
        }}
      />
    </>
  );
}
