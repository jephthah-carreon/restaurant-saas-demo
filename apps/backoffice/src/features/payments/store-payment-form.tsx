import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { backoffice } from '../../shared/api';
import { sessionKey, signedOut } from '../../shared/session';
import { paymentsQuery, type StorePaymentSettings } from './payments-query';

const tipsMessage = 'Enter one to 3 different tips, each a whole percent from 1 to 50.';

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
    surchargePercent: z
      .string()
      .trim()
      .regex(/^\d{1,2}(\.\d{1,2})?$/, 'Enter a card surcharge from 0 to 10%.')
      .transform((text) => Math.round(Number(text) * 100))
      .refine((basisPoints) => basisPoints <= 1000, 'Enter a card surcharge from 0 to 10%.'),
    deliveryFee: z
      .string()
      .trim()
      .regex(/^\d{1,3}(\.\d{1,2})?$/, 'Enter a delivery fee from 0 to 100.00.')
      .transform((text) => Math.round(Number(text) * 100))
      .refine((minor) => minor <= 10000, 'Enter a delivery fee from 0 to 100.00.'),
  })
  .refine((values) => values.webCard || values.webWallets, {
    path: ['webCard'],
    message: 'The storefront needs at least one way to pay: cards or wallets.',
  });

type Values = z.input<typeof schema>;

const serverFields = {
  webCard: 'webCard',
  webWallets: 'webWallets',
  posCash: 'posCash',
  posCard: 'posCard',
  kioskCard: 'kioskCard',
  tipsEnabled: 'tipsEnabled',
  tipPercentages: 'tipPercentages',
  surchargeBasisPoints: 'surchargePercent',
  deliveryFeeMinor: 'deliveryFee',
} as const satisfies Record<string, keyof Values>;

function valuesOf(store: StorePaymentSettings): Values {
  return {
    webCard: store.webCard,
    webWallets: store.webWallets,
    posCash: store.posCash,
    posCard: store.posCard,
    kioskCard: store.kioskCard,
    tipsEnabled: store.tipsEnabled,
    tipPercentages: store.tipPercentages.join(', '),
    surchargePercent: String(store.surchargeBasisPoints / 100),
    deliveryFee: (store.deliveryFeeMinor / 100).toFixed(2),
  };
}

const methods = [
  ['webCard', 'Storefront: cards'],
  ['webWallets', 'Storefront: wallets (Apple Pay, Google Pay)'],
  ['posCash', 'POS: cash'],
  ['posCard', 'POS: cards on a reader'],
  ['kioskCard', 'Kiosk: cards on a reader'],
] as const;

/** Focuses the element once, when it mounts: a stable ref, so later renders leave focus where the user put it. */
const focusOnMount = (node: HTMLElement | null) => node?.focus();

/** One store's payment methods by order source, tips, card surcharge and delivery fee. */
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
  const [stale, setStale] = useState(false);
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(store),
  });

  function show(fresh: StorePaymentSettings) {
    setEtag(fresh.etag);
    setSaved(fresh.saved);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
  }

  async function reload() {
    form.clearErrors('root');
    const page = await queryClient.fetchQuery({ ...paymentsQuery(), staleTime: 0 });
    const found = page.stores.find((row) => row.storeId === store.storeId);
    setStale(false);
    if (found) {
      show(found);
      form.setFocus('webCard');
    } else {
      form.setError('root', {
        message: 'This store is no longer one of yours. Refresh the page to see your stores.',
      });
    }
  }
  const { errors, isSubmitting } = form.formState;
  const headingId = `payments-${store.storeId}`;

  const submit = form.handleSubmit(async (values) => {
    const { data, error, response } = await backoffice.PUT(
      '/api/backoffice/payments/stores/{storeId}',
      {
        params: { path: { storeId: store.storeId }, header: { 'If-Match': etag } },
        body: {
          webCard: values.webCard,
          webWallets: values.webWallets,
          posCash: values.posCash,
          posCard: values.posCard,
          kioskCard: values.kioskCard,
          tipsEnabled: values.tipsEnabled,
          tipPercentages: values.tipPercentages,
          surchargeBasisPoints: values.surchargePercent,
          deliveryFeeMinor: values.deliveryFee,
        },
      },
    );
    if (data) {
      show(data);
      void queryClient.invalidateQueries({ queryKey: paymentsQuery().queryKey });
      onSaved(`${data.storeName} payment settings saved.`);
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
    const failed = Object.entries(serverFields).filter(([serverField]) => byField[serverField]);
    for (const [serverField, field] of failed) {
      form.setError(field, { message: byField[serverField] });
    }

    if (failed[0]) {
      form.setFocus(failed[0][1]);
    } else {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't save the payment settings. Try again."),
      });
      void queryClient.invalidateQueries({ queryKey: paymentsQuery().queryKey });
    }
  });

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
      <form
        noValidate
        onSubmit={(event) =>
          void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
        }
      >
        <fieldset disabled={!canChange} className="flex flex-col gap-4">
          {stale ? (
            <Banner.Warning>
              <span>
                Someone changed these settings since you opened them. Reload to see their change,
                then make yours again.
              </span>{' '}
              <Button
                variant="secondary"
                ref={focusOnMount}
                onClick={() =>
                  void reload().catch(() => form.setError('root', { message: unreachableMessage }))
                }
              >
                Reload
              </Button>
            </Banner.Warning>
          ) : null}
          {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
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
          <Field.Root error={errors.surchargePercent?.message}>
            <Field.Label>Card surcharge (%)</Field.Label>
            <Field.Control inputMode="decimal" {...form.register('surchargePercent')} />
            <Field.Hint>Added to card payments, from 0 to 10%.</Field.Hint>
            <Field.Error />
          </Field.Root>
          <Field.Root error={errors.deliveryFee?.message}>
            <Field.Label>Delivery fee ({currency})</Field.Label>
            <Field.Control inputMode="decimal" {...form.register('deliveryFee')} />
            <Field.Error />
          </Field.Root>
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
