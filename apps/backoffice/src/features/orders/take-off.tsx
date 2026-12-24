import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { formatMoney, parseMinorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { orderQuery, ordersKey, type Order } from './orders-query';

const schema = z
  .object({
    kind: z.enum(['percent', 'amount']),
    off: z.string().trim(),
    reason: z
      .string()
      .trim()
      .min(1, 'Say why, in up to 160 characters.')
      .max(160, 'Say why, in up to 160 characters.'),
  })
  .superRefine(({ kind, off }, context) => {
    const refuse = (message: string) =>
      context.addIssue({ code: 'custom', path: ['off'], message });
    if (kind === 'percent' && !(/^\d{1,3}$/.test(off) && Number(off) >= 1 && Number(off) <= 100)) {
      refuse('Enter a whole number from 1 to 100.');
    }

    if (kind === 'amount' && (parseMinorUnits(off) ?? 0) < 1) {
      refuse('Enter an amount from 0.01, such as 5.00.');
    }
  });

type Values = z.infer<typeof schema>;

const empty: Values = { kind: 'percent', off: '', reason: '' };
const formFields: Record<string, keyof Values> = {
  percent: 'off',
  amountOff: 'off',
  reason: 'reason',
};

/** Takes something off an order that isn't paid yet. What came of it stays when the order can't get a discount any more. */
export function TakeOff({ order }: { order: Order }) {
  const { id, storeId, total, etag, canDiscount } = order;
  const queryClient = useQueryClient();
  const [said, setSaid] = useState('');
  /** The version staff started from. The live board brings newer ones, and what was typed isn't meant for those. */
  const [from, setFrom] = useState<string | null>(null);
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: empty });
  const { save, stale, reload } = useSave(form, {
    formField: (field) => formFields[field],
    fallback: "Couldn't take it off. Try again.",
    refreshes: ordersKey(storeId),
  });
  const { errors, isSubmitting } = form.formState;
  const kind = useWatch({ control: form.control, name: 'kind' });

  const submit = form.handleSubmit(({ off, reason, ...values }) => {
    const isPercent = values.kind === 'percent';
    setSaid('');
    return save(
      () =>
        backoffice.POST('/api/backoffice/stores/{storeId}/orders/{orderId}/discounts', {
          params: { path: { storeId, orderId: id }, header: { 'If-Match': from ?? etag } },
          body: {
            percent: isPercent ? Number(off) : null,
            amountOff: isPercent
              ? null
              : { amount: parseMinorUnits(off) ?? 0, currency: total.currency },
            reason,
          },
        }),
      async (saved) => {
        queryClient.setQueryData(orderQuery(storeId, id, saved.etag).queryKey, saved);
        await queryClient.invalidateQueries({ queryKey: ordersKey(storeId) });
        form.reset(empty);
        setFrom(null);
        setSaid(`The customer now pays ${formatMoney(saved.total)}.`);
      },
    );
  });

  function show(fresh: Order) {
    queryClient.setQueryData(orderQuery(storeId, id, fresh.etag).queryKey, fresh);
    void queryClient.invalidateQueries({ queryKey: ordersKey(storeId) });
    setFrom(fresh.etag);
    return true;
  }

  return (
    <>
      <p role="status" className="text-sm font-medium empty:hidden">
        {said}
      </p>
      <FormProblem message={errors.root?.message} />
      {canDiscount ? (
        <form
          noValidate
          aria-labelledby="take-off"
          onChange={() => setFrom(from ?? etag)}
          onSubmit={(event) => void submit(event)}
          className="border-border flex flex-col gap-4 border-t pt-4"
        >
          <h3 id="take-off" className="text-sm font-semibold">
            Take something off
          </h3>
          {stale ? (
            <StaleBanner
              thing="order"
              onReload={() =>
                void reload(orderQuery(storeId, id, undefined), show, 'This order is gone.')
              }
            />
          ) : null}
          <fieldset className="flex flex-wrap gap-x-5 gap-y-2 text-sm">
            <legend className="sr-only">Percent or amount</legend>
            {(['percent', 'amount'] as const).map((value) => (
              <label key={value} className="flex items-center gap-2">
                <input
                  type="radio"
                  className="size-5"
                  value={value}
                  {...form.register('kind', {
                    onChange: () => {
                      form.setValue('off', '');
                      form.clearErrors('off');
                    },
                  })}
                />
                {value === 'percent' ? 'A percent' : 'An amount'}
              </label>
            ))}
          </fieldset>
          <Field.Root error={errors.off?.message}>
            <Field.Label>
              {kind === 'percent' ? 'Percent off' : `Amount off (${total.currency})`}
            </Field.Label>
            <Field.Control
              inputMode={kind === 'percent' ? 'numeric' : 'decimal'}
              autoComplete="off"
              {...form.register('off')}
            />
            <Field.Hint>Of the items as they are now. Tax is worked out again.</Field.Hint>
            <Field.Error />
          </Field.Root>
          <Field.Root error={errors.reason?.message}>
            <Field.Label>Reason</Field.Label>
            <Field.Control autoComplete="off" {...form.register('reason')} />
            <Field.Hint>
              For your team and the audit log. The customer doesn&rsquo;t see it.
            </Field.Hint>
            <Field.Error />
          </Field.Root>
          <Button type="submit" className="self-start" disabled={isSubmitting || stale}>
            {isSubmitting ? 'Taking it off…' : 'Take it off'}
          </Button>
        </form>
      ) : null}
    </>
  );
}
