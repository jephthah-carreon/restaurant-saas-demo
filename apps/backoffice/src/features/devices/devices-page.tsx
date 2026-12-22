import { Banner } from '@demo/ui/banner';
import { useSuspenseQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { AddDevice } from './add-device';
import { DeviceRows } from './device-rows';
import { devicesQuery } from './devices-query';

/** The restaurant's POS terminals and kiosks in the stores you work in, and the plan's device allowance. */
export function DevicesPage() {
  const { data } = useSuspenseQuery(devicesQuery());
  const status = useRef<HTMLParagraphElement>(null);
  const [announcement, setAnnouncement] = useState('');

  function announce(text: string) {
    setAnnouncement(text);
    status.current?.focus();
  }

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Devices</h1>
      <p className="text-muted-foreground">
        POS and kiosk apps aren&rsquo;t part of this demo; the API and settings are ready for them.
      </p>
      {data.readOnlyReason ? <Banner.Info>{data.readOnlyReason}</Banner.Info> : null}
      <p>
        {data.allowance.inUse} of {data.allowance.max} devices in use on your plan. Disabled devices
        don&rsquo;t count.
      </p>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      <DeviceRows list={data} onDone={announce} />
      {data.canChange ? <AddDevice onAdded={announce} /> : null}
    </div>
  );
}
