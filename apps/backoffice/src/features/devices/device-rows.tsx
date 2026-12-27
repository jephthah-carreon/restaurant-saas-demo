import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { backoffice } from '../../shared/api';
import { useWrite } from '../../shared/use-write';
import { DeviceSettings } from './device-settings';
import {
  devicesQuery,
  statusNames,
  typeNames,
  type Device,
  type DeviceList,
} from './devices-query';

type Open =
  | { kind: 'settings'; device: Device }
  | { kind: 'disable'; device: Device }
  | { kind: 'pair'; device: Device }
  | { kind: 'code'; device: Device; code: string; expiresAt: string };

/** Each device with what it is, where and its state, and what you can do with it. */
export function DeviceRows({ list, onDone }: { list: DeviceList; onDone: (text: string) => void }) {
  const queryClient = useQueryClient();
  const [open, setOpen] = useState<Open | null>(null);
  const { run, busy, message } = useWrite({
    onRefused: () => void queryClient.invalidateQueries({ queryKey: devicesQuery().queryKey }),
  });

  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: devicesQuery().queryKey });
  }

  async function disable(device: Device) {
    setOpen(null);
    const path = { params: { path: { deviceId: device.id } } };
    const result = await run(
      () => backoffice.POST('/api/backoffice/devices/{deviceId}/disable', path),
      "Couldn't disable the device. Try again.",
    );
    if (result?.data) {
      await refresh();
      onDone(`${device.name} is disabled.`);
    }
  }

  async function pair(device: Device) {
    const path = { params: { path: { deviceId: device.id } } };
    const result = await run(
      () => backoffice.POST('/api/backoffice/devices/{deviceId}/pair', path),
      "Couldn't get a pairing code. Try again.",
    );
    if (result?.data) {
      setOpen({
        kind: 'code',
        device,
        code: result.data.code,
        expiresAt: String(result.data.expiresAt),
      });
      await refresh();
    } else {
      setOpen(null);
    }
  }

  return (
    <>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {list.devices.length === 0 ? <p>No devices yet.</p> : null}
      <ul
        hidden={list.devices.length === 0}
        aria-label="Devices"
        className="divide-border flex flex-col divide-y rounded-md border"
      >
        {list.devices.map((device) => (
          <li key={device.id} className="flex flex-wrap items-center gap-3 p-3">
            <div className="min-w-48 flex-1">
              <p className="font-medium">{device.name}</p>
              <p className="text-muted-foreground text-sm">
                {typeNames[device.type]} at {device.storeName}
                {device.storeArchived ? ' (archived store)' : ''}. {statusNames[device.status]}.
              </p>
            </div>
            {list.canChange ? (
              <div className="flex flex-wrap gap-2">
                {device.storeArchived ? null : (
                  <>
                    <Button
                      variant="secondary"
                      aria-label={`Settings for ${device.name}`}
                      disabled={busy}
                      onClick={() => setOpen({ kind: 'settings', device })}
                    >
                      Settings
                    </Button>
                    <Button
                      variant="secondary"
                      aria-label={`Pair ${device.name}`}
                      disabled={busy}
                      onClick={() =>
                        device.status === 'active'
                          ? setOpen({ kind: 'pair', device })
                          : void pair(device)
                      }
                    >
                      {device.status === 'unpaired' ? 'New code' : 'Pair'}
                    </Button>
                  </>
                )}
                {device.status === 'disabled' ? null : (
                  <Button
                    variant="secondary"
                    aria-label={`Disable ${device.name}`}
                    disabled={busy}
                    onClick={() => setOpen({ kind: 'disable', device })}
                  >
                    Disable
                  </Button>
                )}
              </div>
            ) : null}
          </li>
        ))}
      </ul>
      <Dialog.Root open={open !== null} onOpenChange={(next) => !next && setOpen(null)}>
        <Dialog.Popup>
          {open?.kind === 'settings' ? (
            <DeviceSettings
              device={open.device}
              onSaved={async (saved) => {
                setOpen(null);
                await refresh();
                onDone(`${saved.name} saved.`);
              }}
            />
          ) : open?.kind === 'disable' ? (
            <>
              <Dialog.Title>Disable {open.device.name}?</Dialog.Title>
              <Dialog.Description>
                It stops working until you pair it again, and frees its place on your plan.
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button onClick={() => void disable(open.device)}>Disable device</Button>
              </div>
            </>
          ) : open?.kind === 'pair' ? (
            <>
              <Dialog.Title>Pair {open.device.name} again?</Dialog.Title>
              <Dialog.Description>
                It stops working until you type the new code on it.
              </Dialog.Description>
              <div className="flex justify-end gap-3">
                <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
                <Button
                  disabled={busy}
                  focusableWhenDisabled
                  onClick={() => void pair(open.device)}
                >
                  Get a new code
                </Button>
              </div>
            </>
          ) : open?.kind === 'code' ? (
            <>
              <Dialog.Title>Pairing code for {open.device.name}</Dialog.Title>
              <Dialog.Description>
                Type this code on the device. It works once, for 15 minutes, and won&rsquo;t be
                shown again.
              </Dialog.Description>
              <p className="font-mono text-3xl tracking-widest">{open.code}</p>
              <p className="text-muted-foreground text-sm">
                Works until {new Date(open.expiresAt).toLocaleTimeString()}.
              </p>
              <div className="flex justify-end">
                <Dialog.Close render={<Button />}>Done</Dialog.Close>
              </div>
            </>
          ) : null}
        </Dialog.Popup>
      </Dialog.Root>
    </>
  );
}
