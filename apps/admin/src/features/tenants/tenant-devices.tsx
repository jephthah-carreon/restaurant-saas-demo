import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { devicesQuery, type Device } from './devices-query';
import { tenantPlanQuery } from './plan-query';
import type { Tenant } from './tenants-query';

const typeNames: Record<Device['type'], string> = { pos: 'POS', kiosk: 'Kiosk' };
const statusNames: Record<Device['status'], string> = {
  unpaired: 'waiting to pair',
  active: 'active',
  disabled: 'disabled',
};

/** The tenant's POS terminals and kiosks; staff can disable any of them where allowed. */
export function TenantDevices({ tenant }: { tenant: Tenant }) {
  const devices = useQuery(devicesQuery(tenant.id));
  const session = useQuery(platformSessionQuery());
  const canChange = session.data?.isDemo === false && !tenant.isSeeded;

  return (
    <section aria-labelledby="tenant-devices" className="flex flex-col gap-4">
      <h2 id="tenant-devices" className="text-xl font-semibold">
        POS terminals and kiosks
      </h2>
      {devices.isError && devices.data ? (
        <Banner.Warning>
          This list may be out of date. Refresh the page to see the latest.
        </Banner.Warning>
      ) : null}
      {devices.data ? (
        <DeviceList tenant={tenant} devices={devices.data} canChange={canChange} />
      ) : devices.isError ? (
        <Banner.Danger>
          The device list didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      ) : (
        <p role="status">Loading devices…</p>
      )}
    </section>
  );
}

function DeviceList({
  tenant,
  devices,
  canChange,
}: {
  tenant: Tenant;
  devices: Device[];
  canChange: boolean;
}) {
  const queryClient = useQueryClient();
  const status = useRef<HTMLParagraphElement>(null);
  const [disabling, setDisabling] = useState<Device | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');

  async function disable(device: Device) {
    setDisabling(null);
    setBusy(true);
    setMessage(null);
    setAnnouncement('');
    try {
      const { data, error, response } = await platform.POST(
        '/api/platform/tenants/{tenantId}/devices/{deviceId}/disable',
        { params: { path: { tenantId: tenant.id, deviceId: device.id } } },
      );
      if (data) {
        void queryClient.invalidateQueries({ queryKey: tenantPlanQuery(tenant.id).queryKey });
        await queryClient.invalidateQueries({ queryKey: devicesQuery(tenant.id).queryKey });
        setAnnouncement(`${device.name} is disabled.`);
        status.current?.focus();
      } else {
        setMessage(problemMessage(response, error, "Couldn't disable the device. Try again."));
      }
    } catch {
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <p ref={status} tabIndex={-1} role="status" className="outline-none">
        {announcement}
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {devices.length === 0 ? <p>No devices yet.</p> : null}
      <ul
        hidden={devices.length === 0}
        aria-label="POS terminals and kiosks"
        className="divide-border flex flex-col divide-y rounded-md border"
      >
        {devices.map((device) => (
          <li key={device.id} className="flex flex-wrap items-center gap-3 p-3">
            <div className="min-w-48 flex-1">
              <p className="font-medium">{device.name}</p>
              <p className="text-muted-foreground text-sm">
                {typeNames[device.type]} at {device.storeName}, {statusNames[device.status]}
              </p>
            </div>
            {canChange && device.status !== 'disabled' ? (
              <Button
                variant="secondary"
                aria-label={`Disable ${device.name}`}
                disabled={busy}
                onClick={() => setDisabling(device)}
              >
                Disable
              </Button>
            ) : null}
          </li>
        ))}
      </ul>
      <Dialog.Root open={disabling !== null} onOpenChange={(next) => !next && setDisabling(null)}>
        <Dialog.Popup>
          {disabling ? (
            <>
              <Dialog.Title>Disable {disabling.name}?</Dialog.Title>
              <Dialog.Description>
                It stops working until the restaurant pairs it again, and frees its place on the
                plan.
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void disable(disabling)}>Disable device</Button>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </>
  );
}
