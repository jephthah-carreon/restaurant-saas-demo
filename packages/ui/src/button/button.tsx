import { Button as BaseButton } from '@base-ui/react/button';

const variantClasses = {
  primary: 'bg-primary text-primary-foreground hover:bg-primary/90',
  secondary: 'bg-secondary text-secondary-foreground hover:bg-secondary/80',
  ghost: 'text-foreground hover:bg-muted',
} as const;

export type ButtonVariant = keyof typeof variantClasses;

export type ButtonProps = Omit<BaseButton.Props, 'className'> & {
  variant?: ButtonVariant;
  className?: string;
};

export function Button({ variant = 'primary', className, ...props }: ButtonProps) {
  return (
    <BaseButton
      data-variant={variant}
      className={[
        'inline-flex h-10 items-center justify-center gap-2 rounded-md px-4 text-sm font-medium',
        'focus-visible:outline-ring transition-colors focus-visible:outline-2 focus-visible:outline-offset-2',
        'data-disabled:pointer-events-none data-disabled:opacity-50',
        variantClasses[variant],
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      {...props}
    />
  );
}
