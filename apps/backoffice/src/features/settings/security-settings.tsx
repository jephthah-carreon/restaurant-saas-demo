import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { queryOptions, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { backoffice, read } from '../../shared/api';
import { useWrite } from '../../shared/use-write';
import { mfaQuery } from '../mfa/mfa-query';

export function securitySettingsQuery() {
  return queryOptions({
    queryKey: ['settings', 'security'],
    queryFn: async () => read(await backoffice.GET('/api/backoffice/settings/security')),
  });
}

/** Whether every member needs a second step to sign in; read-only for anyone who can't change it, with the reason. */
export function SecuritySettings() {
  const { data: settings } = useSuspenseQuery(securitySettingsQuery());
  const queryClient = useQueryClient();
  const { run, busy, message } = useWrite();
  const [choice, setChoice] = useState<boolean>();
  const [saved, setSaved] = useState(false);
  const requireStaffMfa = choice ?? settings.requireStaffMfa;

  async function save(event: FormEvent) {
    event.preventDefault();
    setSaved(false);
    const result = await run(
      () => backoffice.PUT('/api/backoffice/settings/security', { body: { requireStaffMfa } }),
      "Couldn't save the settings. Try again.",
    );
    if (result?.data) {
      queryClient.setQueryData(securitySettingsQuery().queryKey, result.data);
      setChoice(undefined);
      setSaved(true);
      await queryClient.invalidateQueries({ queryKey: mfaQuery().queryKey });
    }
  }

  return (
    <form onSubmit={(event) => void save(event)} className="flex flex-col gap-4">
      {settings.readOnlyReason ? <Banner.Info>{settings.readOnlyReason}</Banner.Info> : null}
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      <label className="flex items-center gap-3">
        <input
          type="checkbox"
          checked={requireStaffMfa}
          disabled={!settings.canChange}
          onChange={(event) => {
            if (busy) {
              return;
            }

            setChoice(event.target.checked);
            setSaved(false);
          }}
          aria-describedby="require-mfa-hint"
          className="size-5"
        />
        Require a second sign-in step for all staff
      </label>
      <p id="require-mfa-hint" className="text-muted-foreground text-sm">
        Anyone without one sets it up the next time they sign in, you included.
      </p>
      {settings.canChange ? (
        <Button type="submit" disabled={busy} focusableWhenDisabled className="self-start">
          Save changes
        </Button>
      ) : null}
      <p role="status">{saved ? 'Changes saved.' : ''}</p>
    </form>
  );
}
