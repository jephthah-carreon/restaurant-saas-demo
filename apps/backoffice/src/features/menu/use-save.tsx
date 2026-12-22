import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import type { FieldPath, FieldValues, UseFormReturn } from 'react-hook-form';
import { sessionKey, signedOut } from '../../shared/session';
import { menuQuery, type Menu } from './menu-query';

/** Marks a menu form being saved, so its dialog can wait for the answer. */
export const savingKey = ['save-menu'] as const;

interface Result<T> {
  data?: T | undefined;
  error?: unknown;
  response: Response;
}

/**
 * Sends a menu form and puts a refusal where it belongs: on its field, above the form, or as a change by someone else.
 * `fields` maps the API's field names to the form's.
 */
export function useSave<TValues extends FieldValues, TOutput>(
  form: UseFormReturn<TValues, unknown, TOutput>,
  fields: Record<string, FieldPath<TValues>>,
  fallback: string,
) {
  const queryClient = useQueryClient();
  const [stale, setStale] = useState(false);
  const { mutateAsync } = useMutation({
    mutationKey: savingKey,
    networkMode: 'always',
    mutationFn: (write: () => Promise<unknown>) => write(),
  });

  /** Sends the form and, once accepted, waits for `onSaved`. */
  const save = <T,>(write: () => Promise<Result<T>>, onSaved: (saved: T) => Promise<void>) =>
    mutateAsync(() => send(write, onSaved));

  async function send<T>(
    write: () => Promise<Result<T>>,
    onSaved: (saved: T) => Promise<void>,
  ): Promise<void> {
    let result: Result<T>;
    try {
      result = await write();
    } catch {
      form.setError('root', { message: unreachableMessage });
      return;
    }

    const { data, error, response } = result;
    if (data) {
      await onSaved(data);
      return;
    }

    if (response.status === 401) {
      queryClient.setQueryData(sessionKey, signedOut);
      return;
    }

    if (response.status === 412) {
      setStale(true);
      return;
    }

    const byField = fieldErrors(error);
    if (Object.keys(byField).some((field) => field.startsWith('modifierGroups'))) {
      // The form only sends the groups it read, so one has changed or gone since.
      setStale(true);
      return;
    }

    const failed = Object.entries(fields).filter(([field]) => byField[field]);
    for (const [index, [field, name]] of failed.entries()) {
      form.setError(name, { message: byField[field] }, { shouldFocus: index === 0 });
    }

    if (failed.length === 0) {
      form.setError('root', {
        message: Object.values(byField)[0] ?? problemMessage(response, error, fallback),
      });
      void queryClient.invalidateQueries({ queryKey: menuQuery().queryKey });
    }
  }

  /** Reads the menu again for `show`, which puts the fresh row in the form, or answers false when the row is gone. */
  async function reload(show: (menu: Menu) => boolean, gone: string) {
    form.clearErrors('root');
    try {
      const menu = await queryClient.fetchQuery({ ...menuQuery(), staleTime: 0 });
      if (show(menu)) {
        setStale(false);
      } else {
        form.setError('root', { message: gone });
      }
    } catch {
      form.setError('root', { message: unreachableMessage });
    }
  }

  return { save, stale, reload };
}

/** Focuses the element once, when it mounts: a stable ref, so later renders leave focus where the user put it. */
const focusOnMount = (node: HTMLElement | null) => node?.focus();

export function StaleBanner({ thing, onReload }: { thing: string; onReload: () => void }) {
  return (
    <Banner.Warning>
      <span>
        Someone changed this {thing} since you opened it. Reload to see their change, then make
        yours again.
      </span>{' '}
      <Button variant="secondary" ref={focusOnMount} onClick={onReload}>
        Reload
      </Button>
    </Banner.Warning>
  );
}
