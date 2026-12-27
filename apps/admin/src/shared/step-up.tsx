import { isProblem, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import {
  createContext,
  use,
  useCallback,
  useEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from './api';
import { platformSessionKey } from './session';

interface Result {
  response: Response;
  error?: unknown;
}

type AskForCode = () => Promise<boolean>;

const StepUpContext = createContext<AskForCode | null>(null);

/**
 * Runs a write; if the API asks for a fresh MFA check (403 `auth.step_up_required`), asks for a code and, once it's
 * accepted, sends the write once more. Cancelling returns the refusal unchanged.
 */
export function useStepUp() {
  const askForCode = use(StepUpContext);
  if (!askForCode) {
    throw new Error('useStepUp must be inside StepUpProvider.');
  }

  return useCallback(
    async <T extends Result>(write: () => Promise<T>): Promise<T> => {
      const first = await write();
      if (first.response.status !== 403 || !isProblem(first.error, 'auth.step_up_required')) {
        return first;
      }

      return (await askForCode()) ? write() : first;
    },
    [askForCode],
  );
}

const appCode = z
  .string()
  .transform((code) => code.replace(/\s/g, ''))
  .pipe(z.string().regex(/^[0-9]{6}$/, 'Enter the 6 digits the app shows.'));

const recoveryCode = z
  .string()
  .trim()
  .min(1, 'Enter the code.')
  .max(32, 'Enter one of your recovery codes.');

export function StepUpProvider({ children }: { children: ReactNode }) {
  const [settle, setSettle] = useState<((confirmed: boolean) => void) | null>(null);
  const [recovery, setRecovery] = useState(false);
  const form = useForm({
    resolver: zodResolver(z.object({ code: recovery ? recoveryCode : appCode })),
    defaultValues: { code: '' },
  });
  const { errors, isSubmitting } = form.formState;

  const queryClient = useQueryClient();
  const prompt = useRef<Promise<boolean> | null>(null);
  // Focus goes back to the control that made the write; when that's gone (it was in a dialog that has closed), to the
  // page heading.
  const trigger = useRef<HTMLElement | null>(null);

  const askForCode = useCallback<AskForCode>(() => {
    prompt.current ??= new Promise<boolean>((resolve) => {
      form.reset();
      setRecovery(false);
      const active = document.activeElement;
      trigger.current = active instanceof HTMLElement && active !== document.body ? active : null;
      setSettle(() => resolve);
    }).finally(() => {
      prompt.current = null;
    });
    return prompt.current;
  }, [form]);

  useEffect(() => () => settle?.(false), [settle]);

  function focusAfterClose() {
    if (trigger.current?.isConnected) {
      return trigger.current;
    }

    const heading = document.querySelector<HTMLElement>('main h1');
    heading?.setAttribute('tabindex', '-1');
    return heading;
  }

  function close(confirmed: boolean) {
    settle?.(confirmed);
    setSettle(null);
  }

  const submit = form.handleSubmit(async ({ code }) => {
    const { error, response } = await platform.POST('/api/platform/auth/step-up', {
      body: recovery ? { recoveryCode: code } : { code },
    });
    if (response.ok) {
      close(true);
    } else if (response.status === 401) {
      close(false);
      queryClient.setQueryData(platformSessionKey, null);
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "That code wasn't accepted. Try again."),
      });
    }
  });

  return (
    <StepUpContext value={askForCode}>
      {children}
      <Dialog.Root
        open={settle !== null}
        onOpenChange={(next) => {
          if (!next) {
            close(false);
          }
        }}
      >
        <Dialog.Popup finalFocus={focusAfterClose}>
          <Dialog.Title>Confirm it's you</Dialog.Title>
          <Dialog.Description>
            This change needs a fresh check. Enter a code from your authenticator app, or one of
            your recovery codes.
          </Dialog.Description>
          <form
            noValidate
            onSubmit={(event) =>
              void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
            }
            className="flex flex-col gap-4"
          >
            {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
            <Field.Root error={errors.code?.message}>
              <Field.Label>{recovery ? 'Recovery code' : 'Code'}</Field.Label>
              <Field.Control
                autoComplete="one-time-code"
                inputMode={recovery ? 'text' : 'numeric'}
                {...form.register('code')}
              />
              <Field.Error />
            </Field.Root>
            <Button
              variant="ghost"
              className="self-start"
              onClick={() => {
                setRecovery(!recovery);
                form.setValue('code', '');
                form.clearErrors();
              }}
            >
              {recovery ? 'Use the authenticator app' : 'Use a recovery code'}
            </Button>
            <div className="flex justify-end gap-2">
              <Dialog.Close render={<Button variant="secondary" />}>Cancel</Dialog.Close>
              <Button type="submit" disabled={isSubmitting} focusableWhenDisabled>
                {isSubmitting ? 'Checking…' : 'Confirm'}
              </Button>
            </div>
          </form>
        </Dialog.Popup>
      </Dialog.Root>
    </StepUpContext>
  );
}
