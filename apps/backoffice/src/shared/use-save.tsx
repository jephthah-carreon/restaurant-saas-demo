import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import {
  useMutation,
  useQueryClient,
  type FetchQueryOptions,
  type QueryKey,
} from '@tanstack/react-query';
import { useState } from 'react';
import type { FieldPath, FieldValues, UseFormReturn } from 'react-hook-form';
import { sessionKey, signedOut } from './session';

/** Marks a form being saved, so its dialog can wait for the answer. */
export const savingKey = ['save'] as const;

/** The server can have saved a change whose answer never arrived. */
const maybeSaved = 'Your change may have been saved, so check before you send it again.';

interface Result<T> {
  data?: T | undefined;
  error?: unknown;
  response: Response;
}

/**
 * Sends a form and puts a refusal where it belongs: on its field, above the form, or as a change by someone else.
 * `formField` answers the form's field for one the API names, `refreshes` is what to read again after a refusal that
 * belongs to no field, and `isStale` says that refused fields mean the form shows something that is gone.
 */
export function useSave<TValues extends FieldValues, TOutput>(
  form: UseFormReturn<TValues, unknown, TOutput>,
  {
    formField,
    fallback,
    refreshes,
    isStale = () => false,
  }: {
    formField: (field: string) => FieldPath<TValues> | undefined;
    fallback: string;
    refreshes: QueryKey;
    isStale?: (fields: string[]) => boolean;
  },
) {
  const queryClient = useQueryClient();
  const [stale, setStale] = useState(false);
  const { mutateAsync } = useMutation({
    mutationKey: savingKey,
    networkMode: 'always',
    mutationFn: (write: () => Promise<unknown>) => write(),
  });

  /** Sends the form and, once accepted, waits for `onSaved`. `unreachable` is what to say when no answer came. */
  const save = <T,>(
    write: () => Promise<Result<T>>,
    onSaved: (saved: T) => Promise<void>,
    unreachable = `${unreachableMessage} ${maybeSaved}`,
  ) => mutateAsync(() => send(write, onSaved, unreachable));

  async function send<T>(
    write: () => Promise<Result<T>>,
    onSaved: (saved: T) => Promise<void>,
    unreachable: string,
  ): Promise<void> {
    let result: Result<T>;
    try {
      result = await write();
    } catch {
      form.setError('root', { message: unreachable });
      void queryClient.invalidateQueries({ queryKey: refreshes });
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
    if (isStale(Object.keys(byField))) {
      setStale(true);
      return;
    }

    const failed = Object.entries(byField).flatMap(([field, message]) => {
      const name = formField(field);
      return name ? [{ name, message }] : [];
    });
    for (const [index, { name, message }] of failed.entries()) {
      form.setError(name, { message }, { shouldFocus: index === 0 });
    }

    if (failed.length === 0) {
      form.setError('root', {
        message: Object.values(byField)[0] ?? problemMessage(response, error, fallback),
      });
      void queryClient.invalidateQueries({ queryKey: refreshes });
    }
  }

  /** Reads `source` again for `show`, which puts the fresh row in the form, or answers false when the row is gone. */
  async function reload<T, TKey extends QueryKey>(
    source: FetchQueryOptions<T, Error, T, TKey>,
    show: (fresh: T) => boolean,
    gone: string,
  ) {
    form.clearErrors('root');
    try {
      const fresh = await queryClient.fetchQuery({
        ...source,
        staleTime: 0,
        networkMode: 'always',
      });
      if (show(fresh)) {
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

/** A refusal that belongs to no field. It stays in view, since the button that caused it can be a long way down. */
export function FormProblem({ message }: { message: string | undefined }) {
  return message ? (
    <div className="sticky top-0 z-10">
      <Banner.Danger>{message}</Banner.Danger>
    </div>
  ) : null;
}

/** Focuses the element once, when it mounts: a stable ref, so later renders leave focus where the user put it. */
const focusOnMount = (node: HTMLElement | null) => node?.focus();

/** Says someone else changed `thing`, or, for one that isn't saved yet, the menu it goes on. */
export function StaleBanner({
  thing,
  isNew = false,
  onReload,
}: {
  thing: string;
  isNew?: boolean;
  onReload: () => void;
}) {
  return (
    <Banner.Warning>
      <span>
        {isNew
          ? `Someone changed the menu since you opened this. Reload to see their change; what you entered stays.`
          : `Someone changed this ${thing} since you opened it. Reload to see their change, then make yours again.`}
      </span>{' '}
      <Button variant="secondary" ref={focusOnMount} onClick={onReload}>
        Reload
      </Button>
    </Banner.Warning>
  );
}
