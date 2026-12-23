import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import type { RefObject } from 'react';
import { useForm } from 'react-hook-form';
import { platform } from '../../shared/api';
import { reasonSchema } from './reason-schema';
import type { SupportSession } from './support-query';
import type { useSupportWrite } from './use-support-write';

interface AllowChangesDialogProps {
  session: SupportSession | undefined;
  run: ReturnType<typeof useSupportWrite>['run'];
  onClose: () => void;
  finalFocus?: RefObject<HTMLElement | null>;
}

/** Lets your support session make changes, with a reason the restaurant sees (D1.2k, B3). */
export function AllowChangesDialog({ session, run, onClose, finalFocus }: AllowChangesDialogProps) {
  const form = useForm({
    resolver: zodResolver(reasonSchema(session?.isTenantSeeded === true)),
    defaultValues: { reason: '' },
  });

  const allow = form.handleSubmit(async ({ reason }) => {
    if (!session) {
      return;
    }

    onClose();
    const allowed = await run(
      () =>
        platform.POST('/api/platform/support-sessions/{id}/allow-changes', {
          params: { path: { id: session.id } },
          body: { reason },
        }),
      {
        done: `Changes allowed in ${session.tenantName}. Reload the back office to see it.`,
        fallback: "Couldn't allow changes. Try again.",
      },
    );
    if (allowed) {
      form.reset();
    }
  });

  return (
    <Dialog.Root
      open={session !== undefined}
      onOpenChange={(open) => {
        if (!open) {
          form.reset();
          onClose();
        }
      }}
    >
      <Dialog.Popup {...(finalFocus ? { finalFocus } : {})}>
        <form noValidate onSubmit={(event) => void allow(event)} className="flex flex-col gap-4">
          <Dialog.Title>Allow changes in {session?.tenantName}?</Dialog.Title>
          <Dialog.Description>
            Your session can then change what the Platform Support role covers until it ends. The
            restaurant sees the reason in its audit log and in its notice.
          </Dialog.Description>
          <Field.Root error={form.formState.errors.reason?.message}>
            <Field.Label>Reason for changes</Field.Label>
            <Field.Control type="text" autoComplete="off" {...form.register('reason')} />
            {session?.isTenantSeeded ? (
              <Field.Hint>Other visitors can read it, so keep it short.</Field.Hint>
            ) : null}
            <Field.Error />
          </Field.Root>
          <div className="flex justify-end gap-3">
            <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
            <Button type="submit">Allow changes</Button>
          </div>
        </form>
      </Dialog.Popup>
    </Dialog.Root>
  );
}
