import {
  Children,
  createContext,
  isValidElement,
  use,
  useId,
  type ComponentProps,
  type ReactNode,
} from 'react';

interface FieldState {
  controlId: string;
  hintId: string;
  errorId: string;
  error: string | undefined;
  hasHint: boolean;
}

const FieldContext = createContext<FieldState | null>(null);

function useField(part: string) {
  const field = use(FieldContext);
  if (!field) {
    throw new Error(`Field.${part} must be inside Field.Root.`);
  }

  return field;
}

function Root({ error, children }: { error?: string | undefined; children: ReactNode }) {
  const id = useId();
  const hasHint = containsHint(children);
  return (
    <FieldContext
      value={{
        controlId: `${id}-control`,
        hintId: `${id}-hint`,
        errorId: `${id}-error`,
        error,
        hasHint,
      }}
    >
      <div className="flex flex-col gap-1.5">{children}</div>
    </FieldContext>
  );
}

function containsHint(children: ReactNode): boolean {
  return Children.toArray(children).some((child) => isValidElement(child) && child.type === Hint);
}

function Label({ children }: { children: ReactNode }) {
  const { controlId } = useField('Label');
  return (
    <label htmlFor={controlId} className="text-sm font-medium">
      {children}
    </label>
  );
}

function Control({ className, ...props }: ComponentProps<'input'>) {
  const { controlId, hintId, errorId, error, hasHint } = useField('Control');
  const describedBy = [hasHint ? hintId : undefined, error ? errorId : undefined]
    .filter(Boolean)
    .join(' ');
  return (
    <input
      id={controlId}
      aria-invalid={error ? true : undefined}
      aria-describedby={describedBy || undefined}
      className={[
        'border-border bg-background h-10 rounded-md border px-3 text-sm',
        'focus-visible:outline-ring focus-visible:outline-2 focus-visible:outline-offset-2',
        'aria-invalid:border-red-700',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      {...props}
    />
  );
}

function Select({ className, ...props }: ComponentProps<'select'>) {
  const { controlId, hintId, errorId, error, hasHint } = useField('Select');
  const describedBy = [hasHint ? hintId : undefined, error ? errorId : undefined]
    .filter(Boolean)
    .join(' ');
  return (
    <select
      id={controlId}
      aria-invalid={error ? true : undefined}
      aria-describedby={describedBy || undefined}
      className={[
        'border-border bg-background h-10 rounded-md border px-3 text-sm',
        'focus-visible:outline-ring focus-visible:outline-2 focus-visible:outline-offset-2',
        'aria-invalid:border-red-700',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      {...props}
    />
  );
}

function Hint({ children }: { children: ReactNode }) {
  const { hintId } = useField('Hint');
  return (
    <p id={hintId} className="text-muted-foreground text-sm">
      {children}
    </p>
  );
}

function FieldError() {
  const { errorId, error } = useField('Error');
  if (!error) {
    return null;
  }

  return (
    <p id={errorId} data-field-error="" className="text-sm text-red-700">
      {error}
    </p>
  );
}

/**
 * A labelled input or select: `Root` takes the error, `Label`, `Control` (or `Select`) and `Hint` wire themselves up,
 * `Error` shows it.
 */
export const Field = { Root, Label, Control, Select, Hint, Error: FieldError };
