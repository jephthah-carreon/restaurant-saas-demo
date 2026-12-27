import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useEffect, useRef, useState, type SyntheticEvent } from 'react';

/** The email is known to password managers only when an input holds it, so it is one that can't be changed. */
export function PasswordForm({
  email,
  isNew,
  action,
  send,
  onDone,
}: {
  email?: string;
  isNew: boolean;
  action: { label: string; busy: string; fallback: string };
  send: (password: string) => Promise<{ error?: unknown; response: Response }>;
  onDone: () => void;
}) {
  const [password, setPassword] = useState('');
  const [sending, setSending] = useState(false);
  const [problem, setProblem] = useState<{ field?: string; form?: string }>({});

  const control = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (problem.field) {
      control.current?.focus();
    }
  }, [problem]);

  async function submit(event: SyntheticEvent) {
    event.preventDefault();
    if (password === '') {
      setProblem({ field: isNew ? 'Enter a new password.' : 'Enter your password.' });
      return;
    }

    setSending(true);
    setProblem({});
    try {
      const { error, response } = await send(password);
      if (response.ok) {
        onDone();
        return;
      }

      const byField = fieldErrors(error);
      const field = byField.password ?? byField.newPassword;
      setProblem(field ? { field } : { form: problemMessage(response, error, action.fallback) });
    } catch {
      setProblem({ form: unreachableMessage });
    } finally {
      setSending(false);
    }
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      {problem.form ? <Banner.Danger>{problem.form}</Banner.Danger> : null}
      {email === undefined ? null : (
        <Field.Root>
          <Field.Label>Email</Field.Label>
          <Field.Control type="email" autoComplete="username" readOnly value={email} />
        </Field.Root>
      )}
      <Field.Root error={problem.field}>
        <Field.Label>{isNew ? 'New password' : 'Password'}</Field.Label>
        <Field.Control
          ref={control}
          type="password"
          autoComplete={isNew ? 'new-password' : 'current-password'}
          maxLength={512}
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
        {isNew ? (
          <Field.Hint>
            At least 8 characters, with a capital letter, a small letter, a number and a symbol.
          </Field.Hint>
        ) : null}
        <div aria-live="polite">
          <Field.Error />
        </div>
      </Field.Root>
      <Button type="submit" disabled={sending} focusableWhenDisabled>
        {sending ? action.busy : action.label}
      </Button>
    </form>
  );
}
