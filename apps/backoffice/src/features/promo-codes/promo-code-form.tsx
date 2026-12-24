import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { majorUnits, parseMinorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { promoCodesQuery, type PromoCode, type PromoCodes } from './promo-codes-query';

const maxAmount = 75_000;
const maxUsesLimit = 100_000;
const amountMessage = 'Enter an amount from 0.01 to 750, such as 5.00.';

/** An amount in major units, as minor units; null for one that can't be used. */
function amountOf(text: string) {
  const amount = parseMinorUnits(text);
  return amount !== null && amount >= 1 && amount <= maxAmount ? amount : null;
}

/** A whole number from 1 to `max`; null for anything else. */
function countOf(text: string, max: number) {
  const count = /^\d{1,6}$/.test(text) ? Number(text) : 0;
  return count >= 1 && count <= max ? count : null;
}

const schema = z
  .object({
    code: z
      .string()
      .trim()
      .regex(/^[a-z\d-]{3,40}$/i, 'Use 3 to 40 letters, digits and hyphens.'),
    kind: z.enum(['percent', 'amount']),
    off: z.string().trim(),
    minimumOrder: z.string().trim(),
    startsOn: z.string(),
    endsOn: z.string(),
    maxUses: z.string().trim(),
  })
  .superRefine(({ kind, off, minimumOrder, startsOn, endsOn, maxUses }, context) => {
    const refuse = (path: string, message: string) =>
      context.addIssue({ code: 'custom', path: [path], message });
    if (kind === 'percent' && countOf(off, 99) === null) {
      refuse('off', 'Enter a whole number from 1 to 99.');
    }

    if (kind === 'amount' && amountOf(off) === null) {
      refuse('off', amountMessage);
    }

    if (minimumOrder !== '' && amountOf(minimumOrder) === null) {
      refuse('minimumOrder', amountMessage);
    }

    if (startsOn !== '' && endsOn !== '' && endsOn < startsOn) {
      refuse('endsOn', "The last day can't be before the first.");
    }

    if (maxUses !== '' && countOf(maxUses, maxUsesLimit) === null) {
      refuse('maxUses', 'Enter a whole number from 1 to 100000.');
    }
  });

type Values = z.infer<typeof schema>;

const valuesOf = (promoCode: PromoCode | null): Values => ({
  code: promoCode?.code ?? '',
  kind: promoCode?.amountOff ? 'amount' : 'percent',
  off: promoCode?.amountOff
    ? majorUnits(promoCode.amountOff.amount)
    : String(promoCode?.percent ?? ''),
  minimumOrder: promoCode?.minimumOrder ? majorUnits(promoCode.minimumOrder.amount) : '',
  startsOn: promoCode?.startsOn ?? '',
  endsOn: promoCode?.endsOn ?? '',
  maxUses: String(promoCode?.maxUses ?? ''),
});

const formFields: Record<string, keyof Values> = {
  code: 'code',
  percent: 'off',
  amountOff: 'off',
  minimumOrder: 'minimumOrder',
  startsOn: 'startsOn',
  endsOn: 'endsOn',
  maxUses: 'maxUses',
};

export function PromoCodeForm({
  promoCode,
  currency,
  onSaved,
}: {
  /** The code to change; null to add one. */
  promoCode: PromoCode | null;
  currency: string;
  onSaved: (saved: PromoCode) => Promise<void>;
}) {
  const [current, setCurrent] = useState(promoCode);
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(promoCode),
  });
  const { save, stale, reload } = useSave(form, {
    formField: (field) => formFields[field],
    fallback: "Couldn't save the code. Try again.",
    refreshes: promoCodesQuery().queryKey,
  });
  const { errors, isSubmitting, isSubmitted } = form.formState;
  const kind = useWatch({ control: form.control, name: 'kind' });

  const submit = form.handleSubmit((values) => {
    const money = (text: string) => {
      const amount = amountOf(text);
      return amount === null ? null : { amount, currency };
    };
    const isPercent = values.kind === 'percent';
    const body = {
      code: values.code,
      percent: isPercent ? Number(values.off) : null,
      amountOff: isPercent ? null : money(values.off),
      minimumOrder: money(values.minimumOrder),
      startsOn: values.startsOn || null,
      endsOn: values.endsOn || null,
      maxUses: values.maxUses ? Number(values.maxUses) : null,
    };
    return save(
      () =>
        current
          ? backoffice.PUT('/api/backoffice/promo-codes/{promoCodeId}', {
              params: {
                path: { promoCodeId: current.id },
                header: { 'If-Match': current.etag },
              },
              body,
            })
          : backoffice.POST('/api/backoffice/promo-codes', { body }),
      onSaved,
    );
  });

  function show({ promoCodes }: PromoCodes) {
    const found = promoCodes.find(({ id }) => id === current?.id);
    if (found) {
      setCurrent(found);
      form.reset(valuesOf(found), { keepFieldsRef: true });
      form.setFocus('code');
    }

    return found !== undefined;
  }

  return (
    <form noValidate onSubmit={(event) => void submit(event)} className="flex flex-col gap-4">
      <Dialog.Title>{current ? `Edit ${current.code}` : 'Add a promo code'}</Dialog.Title>
      {stale ? (
        <StaleBanner
          thing="code"
          onReload={() =>
            void reload(promoCodesQuery(), show, 'This code is gone. Close this to see the others.')
          }
        />
      ) : null}
      <FormProblem message={errors.root?.message} />
      <Field.Root error={errors.code?.message}>
        <Field.Label>Code</Field.Label>
        <Field.Control
          autoComplete="off"
          autoCapitalize="characters"
          spellCheck={false}
          {...form.register('code')}
        />
        <Field.Hint>Customers can type it in capitals or not.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <fieldset className="flex flex-wrap gap-x-5 gap-y-2 text-sm">
        <legend className="mb-1.5 text-sm font-medium">Takes off</legend>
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
        <Field.Label>{kind === 'percent' ? 'Percent off' : `Amount off (${currency})`}</Field.Label>
        <Field.Control
          inputMode={kind === 'percent' ? 'numeric' : 'decimal'}
          autoComplete="off"
          {...form.register('off')}
        />
        <Field.Hint>Of the items, before delivery, surcharge, tip and added tax.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.minimumOrder?.message}>
        <Field.Label>Minimum order ({currency}, optional)</Field.Label>
        <Field.Control inputMode="decimal" autoComplete="off" {...form.register('minimumOrder')} />
        <Field.Hint>What the items must come to before the discount.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field.Root error={errors.startsOn?.message}>
          <Field.Label>First day (optional)</Field.Label>
          <Field.Control
            type="date"
            {...form.register('startsOn', {
              // The days are checked together.
              onChange: () => isSubmitted && void form.trigger('endsOn'),
            })}
          />
          <Field.Error />
        </Field.Root>
        <Field.Root error={errors.endsOn?.message}>
          <Field.Label>Last day (optional)</Field.Label>
          <Field.Control type="date" {...form.register('endsOn')} />
          <Field.Error />
        </Field.Root>
      </div>
      <Field.Root error={errors.maxUses?.message}>
        <Field.Label>How many orders can use it (optional)</Field.Label>
        <Field.Control inputMode="numeric" autoComplete="off" {...form.register('maxUses')} />
        <Field.Hint>A cancelled or expired order gives its use back.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <div className="flex justify-end gap-3">
        <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
        <Button type="submit" disabled={isSubmitting || stale}>
          {isSubmitting ? 'Saving…' : current ? 'Save code' : 'Add code'}
        </Button>
      </div>
    </form>
  );
}
