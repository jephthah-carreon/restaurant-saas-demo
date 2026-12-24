import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { majorUnits, parseMinorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm, type FieldPath, type UseFormReturn } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { paymentsQuery, type PaymentSettings, type StorePaymentSettings } from './payments-query';
import { SurchargeFields, surchargeSchema, surchargeValuesOf } from './surcharge-fields';

const tipsMessage = 'Enter one to 3 different tips, each a whole percent from 1 to 50.';

const deliveryFeeMessage = 'Enter a delivery fee from 0 to 100.00.';

const schema = z
  .object({
    webCard: z.boolean(),
    webWallets: z.boolean(),
    posCash: z.boolean(),
    posCard: z.boolean(),
    kioskCard: z.boolean(),
    tipsEnabled: z.boolean(),
    tipPercentages: z
      .string()
      .transform((text) => text.split(',').map((part) => part.trim()))
      .pipe(
        z
          .array(z.string().regex(/^\d+$/, tipsMessage).transform(Number))
          .min(1, tipsMessage)
          .max(3, tipsMessage)
          .refine((tips) => tips.every((tip) => tip >= 1 && tip <= 50), tipsMessage)
          .refine((tips) => new Set(tips).size === tips.length, tipsMessage),
      ),
    deliveryFee: z
      .string()
      .transform(parseMinorUnits)
      .pipe(z.number(deliveryFeeMessage).max(10000, deliveryFeeMessage)),
    surcharge: surchargeSchema,
  })
  .refine((values) => values.webCard || values.webWallets, {
    path: ['webCard'],
    message: 'The storefront needs at least one way to pay: cards or wallets.',
  });

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;
export type PaymentForm = UseFormReturn<Values, unknown, Output>;

const serverFields = {
  webCard: 'webCard',
  webWallets: 'webWallets',
  posCash: 'posCash',
  posCard: 'posCard',
  kioskCard: 'kioskCard',
  tipsEnabled: 'tipsEnabled',
  tipPercentages: 'tipPercentages',
  deliveryFeeMinor: 'deliveryFee',
  'surcharge.name': 'surcharge.name',
  'surcharge.percent': 'surcharge.percent',
  'surcharge.onSundays': 'surcharge.onSundays',
  // The days have one message, under the list.
  'surcharge.dates': 'surcharge.onSundays',
} as const satisfies Record<string, FieldPath<Values>>;

const formField = (field: string) =>
  Object.entries(serverFields).find(([serverField]) => serverField === field)?.[1];

function valuesOf(store: StorePaymentSettings): Values {
  return {
    webCard: store.webCard,
    webWallets: store.webWallets,
    posCash: store.posCash,
    posCard: store.posCard,
    kioskCard: store.kioskCard,
    tipsEnabled: store.tipsEnabled,
    tipPercentages: store.tipPercentages.join(', '),
    deliveryFee: majorUnits(store.deliveryFeeMinor),
    surcharge: surchargeValuesOf(store),
  };
}

const methods = [
  ['webCard', 'Storefront: cards'],
  ['webWallets', 'Storefront: wallets (Apple Pay, Google Pay)'],
  ['posCash', 'POS: cash'],
  ['posCard', 'POS: cards on a reader'],
  ['kioskCard', 'Kiosk: cards on a reader'],
] as const;

/** One store's payment methods by order source, tips, delivery fee and surcharge. */
export function StorePaymentForm({
  store,
  currency,
  canChange,
  onSaved,
}: {
  store: StorePaymentSettings;
  currency: string;
  canChange: boolean;
  onSaved: (text: string) => void;
}) {
  const queryClient = useQueryClient();
  const [etag, setEtag] = useState(store.etag);
  const [saved, setSaved] = useState(store.saved);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(store),
  });

  function show(fresh: StorePaymentSettings) {
    setEtag(fresh.etag);
    setSaved(fresh.saved);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
  }

  function showReloaded({ stores }: PaymentSettings) {
    const found = stores.find((row) => row.storeId === store.storeId);
    if (!found) {
      return false;
    }

    show(found);
    form.setFocus('webCard');
    return true;
  }

  const { save, stale, reload } = useSave(form, {
    formField,
    fallback: "Couldn't save the payment settings. Try again.",
    refreshes: paymentsQuery().queryKey,
  });
  const { errors, isSubmitting } = form.formState;
  const headingId = `payments-${store.storeId}`;

  const submit = form.handleSubmit((values) =>
    save(
      () =>
        backoffice.PUT('/api/backoffice/payments/stores/{storeId}', {
          params: { path: { storeId: store.storeId }, header: { 'If-Match': etag } },
          body: {
            webCard: values.webCard,
            webWallets: values.webWallets,
            posCash: values.posCash,
            posCard: values.posCard,
            kioskCard: values.kioskCard,
            tipsEnabled: values.tipsEnabled,
            tipPercentages: values.tipPercentages,
            deliveryFeeMinor: values.deliveryFee,
            surcharge: values.surcharge,
          },
        }),
      (fresh) => {
        show(fresh);
        void queryClient.invalidateQueries({ queryKey: paymentsQuery().queryKey });
        onSaved(`${fresh.storeName} payment settings saved.`);
        return Promise.resolve();
      },
    ),
  );

  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-4 rounded-md border p-4">
      <h2 id={headingId} className="text-lg font-semibold">
        {store.storeName}
      </h2>
      {!saved ? (
        <p className="text-muted-foreground">
          Nobody has changed these yet; they are the defaults.
        </p>
      ) : null}
      <form noValidate onSubmit={(event) => void submit(event)}>
        <fieldset disabled={!canChange} className="flex flex-col gap-4">
          {stale ? (
            <StaleBanner
              thing="store"
              onReload={() =>
                void reload(
                  paymentsQuery(),
                  showReloaded,
                  'This store is no longer one of yours. Refresh the page to see your stores.',
                )
              }
            />
          ) : null}
          <FormProblem message={errors.root?.message} />
          <fieldset
            className="flex flex-col gap-2"
            aria-describedby={errors.webCard?.message ? `${headingId}-methods` : undefined}
          >
            <legend className="font-medium">Ways to pay</legend>
            {methods.map(([name, label]) => (
              <label key={name} className="flex items-center gap-3">
                <input type="checkbox" className="size-5" {...form.register(name)} />
                {label}
              </label>
            ))}
            {errors.webCard?.message ? (
              <p id={`${headingId}-methods`} role="alert" className="text-sm text-destructive">
                {errors.webCard.message}
              </p>
            ) : null}
          </fieldset>
          <label className="flex items-center gap-3">
            <input type="checkbox" className="size-5" {...form.register('tipsEnabled')} />
            Offer a tip
          </label>
          <Field.Root error={errors.tipPercentages?.message}>
            <Field.Label>Tip choices (%)</Field.Label>
            <Field.Control autoComplete="off" {...form.register('tipPercentages')} />
            <Field.Hint>
              Up to 3 whole percents, separated by commas, such as 10, 15, 20.
            </Field.Hint>
            <Field.Error />
          </Field.Root>
          <Field.Root error={errors.deliveryFee?.message}>
            <Field.Label>Delivery fee ({currency})</Field.Label>
            <Field.Control inputMode="decimal" {...form.register('deliveryFee')} />
            <Field.Error />
          </Field.Root>
          <SurchargeFields form={form} canChange={canChange} />
          {canChange ? (
            <div className="flex justify-end">
              <Button type="submit" disabled={isSubmitting || stale}>
                {isSubmitting ? 'Saving…' : `Save ${store.storeName}`}
              </Button>
            </div>
          ) : null}
        </fieldset>
      </form>
    </section>
  );
}
