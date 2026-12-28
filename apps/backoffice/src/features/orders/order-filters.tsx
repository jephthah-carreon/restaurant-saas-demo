import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { capitalized } from '../../shared/dates';
import { statusNames } from './order-names';
import type { OrderFilterValues, OrderStatus } from './orders-query';

const schema = z
  .object({
    search: z.string().trim(),
    status: z.string(),
    from: z.string(),
    to: z.string(),
    refundFailed: z.boolean(),
  })
  .refine(({ from, to }) => !from || !to || from <= to, {
    path: ['to'],
    message: "The last day can't be before the first.",
  });

const all: z.infer<typeof schema> = {
  search: '',
  status: '',
  from: '',
  to: '',
  refundFailed: false,
};

/** What to look for in a store's orders. */
export function OrderFilters({ onApply }: { onApply: (filters: OrderFilterValues) => void }) {
  const form = useForm({ resolver: zodResolver(schema), defaultValues: all });
  const { errors, isSubmitSuccessful } = form.formState;

  return (
    <form
      role="search"
      noValidate
      onSubmit={(event) =>
        void form.handleSubmit(({ search, status, from, to, refundFailed }) =>
          onApply({
            ...(search ? { search } : {}),
            ...(status ? { status: status as OrderStatus } : {}),
            ...(from ? { from } : {}),
            ...(to ? { to } : {}),
            ...(refundFailed ? { refundFailed } : {}),
          }),
        )(event)
      }
      className="flex flex-wrap items-start gap-4"
    >
      <Field.Root>
        <Field.Label>Order number or customer</Field.Label>
        <Field.Control
          type="search"
          maxLength={80}
          autoComplete="off"
          {...form.register('search')}
        />
        <Field.Hint>A name, email address or phone number works too.</Field.Hint>
      </Field.Root>
      <Field.Root>
        <Field.Label>Status</Field.Label>
        <Field.Select {...form.register('status')}>
          <option value="">Any</option>
          {Object.entries(statusNames).map(([status, name]) => (
            <option key={status} value={status}>
              {capitalized(name)}
            </option>
          ))}
        </Field.Select>
      </Field.Root>
      <Field.Root>
        <Field.Label>From</Field.Label>
        <Field.Control type="date" {...form.register('from', { deps: ['to'] })} />
      </Field.Root>
      <Field.Root error={errors.to?.message}>
        <Field.Label>To</Field.Label>
        <Field.Control type="date" {...form.register('to')} />
        <Field.Error />
      </Field.Root>
      <label className="flex items-center gap-2 text-sm sm:pt-9">
        <input type="checkbox" className="size-5" {...form.register('refundFailed')} />
        Only failed refunds
      </label>
      <div className="flex gap-3 sm:pt-[1.625rem]">
        <Button type="submit">Search</Button>
        {isSubmitSuccessful ? (
          <Button
            variant="ghost"
            onClick={() => {
              form.reset();
              form.setFocus('search');
              onApply({});
            }}
          >
            Show all orders
          </Button>
        ) : null}
      </div>
    </form>
  );
}
