import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { formatMoney, parseMinorUnits } from '@demo/ui/money';
import { CartTotals, CheckoutSection, ChoiceGroup, OrderLines } from '@demo/ui/storefront';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState, type ReactNode, type SubmitEvent } from 'react';
import { useForm, useWatch, type FieldPath } from 'react-hook-form';
import type { CartLine } from '../cart/cart-store';
import { detailsOf, notesOf } from '../cart/line-text';
import {
  cartRequest,
  pricedCart,
  quoteQuery,
  type OrderType,
  type Quote,
  type Tip,
} from '../cart/quote-query';
import { typesOffered, type StorefrontMenu } from '../menu/menu-query';
import { forgetTable, readTable, type Table } from '../table/table-store';
import { checkoutQuery, type CheckoutOptions } from './checkout-query';
import { usePayment } from '../../lib/payments/payment';
import { PaymentForm } from '../../lib/payments/payment-form';
import { clock } from '../../shared/clock';
import { appliedCode, PromoCodeField, type PromoEntry } from './promo-code-field';
import { lostWhilePaying, usePlaceOrder } from './use-place-order';

interface Values {
  pickupAt: string;
  contact: { name: string; email: string; phone: string };
  address: { line1: string; line2: string; city: string; region: string; postalCode: string };
  instructions: string;
}

interface TextField {
  name: Exclude<FieldPath<Values>, 'contact' | 'address'>;
  label: string;
  autoComplete: string;
  type?: 'email' | 'tel';
}

const contactFields: TextField[] = [
  { name: 'contact.name', label: 'Name', autoComplete: 'name' },
  { name: 'contact.email', label: 'Email', autoComplete: 'email', type: 'email' },
  { name: 'contact.phone', label: 'Phone', autoComplete: 'tel', type: 'tel' },
];

const addressFields: TextField[] = [
  { name: 'address.line1', label: 'Street address', autoComplete: 'address-line1' },
  {
    name: 'address.line2',
    label: 'Flat, floor or building (optional)',
    autoComplete: 'address-line2',
  },
  { name: 'address.city', label: 'City or suburb', autoComplete: 'address-level2' },
  { name: 'address.region', label: 'State or region', autoComplete: 'address-level1' },
  { name: 'address.postalCode', label: 'Postal code', autoComplete: 'postal-code' },
];

const fieldNames = [
  ...[...contactFields, ...addressFields].map(({ name }) => name),
  'pickupAt',
  'instructions',
] as const;

const orderTypes = { pickup: 'Pickup', delivery: 'Delivery', dineIn: 'Dine-in' };

/** The most a customer can tip, in minor units. */
const maxTip = 10_000;

export function CheckoutForm({
  menu,
  table,
  options,
  lines,
  quote,
  orderType,
  onOrderType,
  tip,
  onTip,
  promo,
  onPromo,
  isUpdating,
  canPay,
  notice,
  isChecking,
  outcome,
}: {
  menu: StorefrontMenu;
  /** The table the order is for, which leaves no other type to choose. */
  table: Table | null;
  options: CheckoutOptions;
  lines: CartLine[];
  quote: Quote;
  orderType: OrderType;
  onOrderType: (type: OrderType) => void;
  tip: Tip | null;
  onTip: (tip: Tip | null) => void;
  promo: PromoEntry;
  onPromo: (promo: PromoEntry) => void;
  isUpdating: boolean;
  canPay: boolean;
  /** What stops the order, or the price from loading. */
  notice: ReactNode;
  /** Whether the page still asks if an order was paid. */
  isChecking: boolean;
  outcome: Parameters<typeof usePlaceOrder>[1];
}) {
  const { store } = menu;
  const { sample, instructions, takesOwnDetails } = options;
  const pickupTimes = options.pickupTimes.map(String);
  const queryClient = useQueryClient();
  const payment = usePayment();
  const { payFor } = usePlaceOrder(store.slug, outcome);
  const [problem, setProblem] = useState<string | null>(null);
  const [isTipWrong, setIsTipWrong] = useState(false);
  const [promoProblem, setPromoProblem] = useState<string | null>(null);
  const promoInput = useRef<HTMLInputElement>(null);
  const extras = { tip, promoCode: appliedCode(promo) };
  const isBusy = useRef(false);
  const form = useForm<Values>({
    defaultValues: {
      pickupAt: '',
      contact: sample?.contact ?? { name: '', email: '', phone: '' },
      address: {
        line1: '',
        city: '',
        region: '',
        postalCode: '',
        ...sample?.address,
        line2: sample?.address.line2 ?? '',
      },
      instructions: '',
    },
  });
  const { errors, isSubmitting } = form.formState;
  const pickupAt = useWatch({ control: form.control, name: 'pickupAt' });
  // A time that filled up stays on show until the customer chooses another or the server refuses it.
  const times =
    pickupAt === '' || pickupTimes.includes(pickupAt) ? pickupTimes : [pickupAt, ...pickupTimes];

  const isReady = payment.state.status === 'ready';
  if (isTipWrong && quote.tipPercentages.length === 0) {
    // The store stopped taking tips, and the field to correct is gone.
    setIsTipWrong(false);
  }

  const canSubmit = canPay && isReady && !isTipWrong && !isSubmitting;

  async function order(values: Values) {
    if (table && !readTable(store.slug)) {
      setProblem('Nothing was charged. Scan the code on your table again.');
      return;
    }

    if (promo.text.trim() !== '' && !promo.isApplied) {
      setPromoProblem('Apply this code first, or clear it.');
      promoInput.current?.focus();
      return;
    }

    const wrong = await payment.actions.validate();
    if (wrong) {
      setProblem(wrong);
      return;
    }

    const refusal = await payFor(
      {
        cart: cartRequest(orderType, lines, extras),
        total: quote.total,
        contact: values.contact,
        address:
          orderType === 'delivery'
            ? { ...values.address, line2: values.address.line2 || null }
            : null,
        pickupAt: orderType === 'pickup' && values.pickupAt ? values.pickupAt : null,
        table: table?.token ?? null,
        instructions: values.instructions || null,
      },
      lines,
    );
    if (!refusal) {
      return;
    }

    if (refusal.quote) {
      queryClient.setQueryData(
        quoteQuery(store.slug, orderType, lines, extras).queryKey,
        pricedCart(lines, refusal.quote),
      );
    }

    if (refusal.reason === 'tableCodeInvalid') {
      forgetTable();
    }

    if (refusal.reason === 'pickupTimeGone') {
      form.setValue('pickupAt', '');
      form.setError(
        'pickupAt',
        { message: 'That time was just taken. Choose another.' },
        { shouldFocus: true },
      );
      void queryClient.invalidateQueries(checkoutQuery(store.slug));
      return;
    }

    const refused = fieldNames.flatMap((name) => {
      const message = refusal.fields?.[name];
      return message ? [{ name, message }] : [];
    });
    for (const [index, { name, message }] of refused.entries()) {
      form.setError(name, { message }, { shouldFocus: index === 0 });
    }

    if (refused.length === 0) {
      setProblem(
        refusal.reason === 'totalChanged' && refusal.quote
          ? `The total changed from ${formatMoney(quote.total)} to ${formatMoney(refusal.quote.total)}. Nothing was charged. Check it, then pay.`
          : refusal.message,
      );
    }
  }

  function submit(event: SubmitEvent) {
    event.preventDefault();
    // A second tap can come before the button shows that the first one counts.
    if (!canSubmit || isBusy.current) {
      return;
    }

    isBusy.current = true;
    setProblem(null);
    void form
      .handleSubmit(order)()
      .finally(() => {
        isBusy.current = false;
      });
  }

  const text = ({ name, label, autoComplete, type }: TextField) => (
    <Field.Root key={name} error={form.getFieldState(name, form.formState).error?.message}>
      <Field.Label>{label}</Field.Label>
      <Field.Control
        type={type ?? 'text'}
        autoComplete={takesOwnDetails ? autoComplete : 'off'}
        readOnly={!takesOwnDetails}
        {...form.register(name, {
          validate: (value) => {
            if (String(value).trim() === '') {
              return name === 'address.line2' || 'Required.';
            }

            return type !== 'email' || /^\S+@\S+$/.test(String(value).trim())
              ? true
              : 'Enter an email address.';
          },
        })}
      />
      <Field.Error />
    </Field.Root>
  );

  const types = typesOffered(menu, table);
  return (
    <form noValidate onSubmit={submit} className="flex max-w-xl flex-col gap-8">
      <CheckoutSection title="How you get it">
        {types.some((type) => type !== orderType) ? (
          <ChoiceGroup
            legend="Order type"
            hint="A delivery can have a fee."
            single
            none={false}
            full={false}
            options={types.map((type) => choice(type, orderTypes[type]))}
            value={[orderType]}
            onChange={([id]) => onOrderType(types.find((type) => type === id) ?? orderType)}
          />
        ) : (
          <p>{table ? `Dine-in, table ${table.name}` : orderTypes[orderType]}</p>
        )}
        {orderType === 'delivery' ? addressFields.map(text) : null}
        {orderType === 'pickup' ? (
          <Field.Root error={errors.pickupAt?.message}>
            <Field.Label>Pickup time</Field.Label>
            <Field.Select {...form.register('pickupAt')}>
              <option value="">As soon as possible</option>
              {times.map((time) => (
                <option key={time} value={time}>
                  {clock(time, store.timeZone)}
                </option>
              ))}
            </Field.Select>
            <Field.Error />
          </Field.Root>
        ) : null}
        <Field.Root error={errors.instructions?.message}>
          <Field.Label>Note (optional)</Field.Label>
          {instructions ? (
            <Field.Select {...form.register('instructions')}>
              <option value="">No note</option>
              {instructions.map((note) => (
                <option key={note} value={note}>
                  {note}
                </option>
              ))}
            </Field.Select>
          ) : (
            <Field.Textarea rows={2} {...form.register('instructions')} />
          )}
          <Field.Error />
        </Field.Root>
      </CheckoutSection>
      <CheckoutSection title="Your details">{contactFields.map(text)}</CheckoutSection>
      {quote.tipPercentages.length > 0 ? (
        <CheckoutSection title="Tip">
          <TipChoice
            percentages={quote.tipPercentages}
            currency={quote.total.currency}
            tip={tip}
            onTip={(value) => {
              setIsTipWrong(value === 'wrong');
              onTip(value === 'wrong' ? null : value);
            }}
          />
        </CheckoutSection>
      ) : null}
      {quote.takesPromoCodes || promo.text !== '' ? (
        <CheckoutSection title="Promo code">
          <PromoCodeField
            entry={promo}
            onEntry={(entry) => {
              setPromoProblem(null);
              onPromo(entry);
            }}
            promo={isUpdating ? null : quote.promo}
            problem={promoProblem}
            inputRef={promoInput}
          />
        </CheckoutSection>
      ) : null}
      <CheckoutSection title="Payment">
        <PaymentForm />
      </CheckoutSection>
      <CheckoutSection title="Your order">
        <OrderLines
          lines={quote.lines.map((line, index) => {
            const inCart = lines[index];
            return {
              id: String(index),
              // The answer has no name for a dish that left the menu.
              name: `${line.quantity} × ${line.name ?? inCart?.name ?? 'A dish'}`,
              details: [
                ...detailsOf(line),
                ...(line.problem !== null && inCart ? notesOf(inCart, line) : []),
              ],
              total: line.problem === null ? formatMoney(line.total) : '',
            };
          })}
        />
      </CheckoutSection>
      <CartTotals
        isUpdating={isUpdating}
        rows={[
          { label: 'Items', amount: formatMoney(quote.subtotal) },
          ...(quote.promo && quote.promo.discount.amount > 0
            ? [
                {
                  label: `Discount (${quote.promo.code})`,
                  amount: formatMoney({
                    ...quote.promo.discount,
                    amount: -quote.promo.discount.amount,
                  }),
                },
              ]
            : []),
          ...(quote.deliveryFee
            ? [{ label: 'Delivery fee', amount: formatMoney(quote.deliveryFee) }]
            : []),
          ...(quote.surcharge
            ? [{ label: quote.surcharge.name, amount: formatMoney(quote.surcharge.amount) }]
            : []),
          ...(quote.tip.amount > 0 ? [{ label: 'Tip', amount: formatMoney(quote.tip) }] : []),
          ...quote.taxes.map(({ name, amount }) => ({
            label: quote.pricesIncludeTax ? `Includes ${name}` : name,
            amount: formatMoney(amount),
          })),
        ]}
        total={formatMoney(quote.total)}
        note="You pay when you tap the button."
      />
      {notice}
      {problem === lostWhilePaying && !isChecking ? (
        <Banner.Info>
          That payment didn&rsquo;t go through. Nothing was charged. Try again.
        </Banner.Info>
      ) : problem ? (
        <Banner.Danger>{problem}</Banner.Danger>
      ) : null}
      <Button type="submit" disabled={!canSubmit} focusableWhenDisabled className="h-12 w-full">
        {isSubmitting ? 'Paying…' : `Pay ${formatMoney(quote.total)}`}
      </Button>
    </form>
  );
}

const choice = (id: string, name: string) => ({ id, name, note: '', disabled: false });

function TipChoice({
  percentages,
  currency,
  tip,
  onTip,
}: {
  percentages: number[];
  currency: string;
  tip: Tip | null;
  onTip: (tip: Tip | 'wrong' | null) => void;
}) {
  const [isOther, setIsOther] = useState(false);
  const [text, setText] = useState('');

  function read(typed: string) {
    if (typed.trim() === '') {
      return null;
    }

    const amount = parseMinorUnits(typed);
    return amount === null || amount > maxTip ? 'wrong' : { amount: { amount, currency } };
  }

  return (
    <>
      <ChoiceGroup
        legend="Add a tip"
        hint="Optional."
        single
        none
        full={false}
        options={[
          ...percentages.map((percent) => choice(String(percent), `${percent}%`)),
          choice('other', 'Other amount'),
        ]}
        value={isOther ? ['other'] : tip?.percent ? [String(tip.percent)] : []}
        onChange={([id]) => {
          setIsOther(id === 'other');
          onTip(id === 'other' ? read(text) : id ? { percent: Number(id) } : null);
        }}
      />
      {isOther ? (
        <Field.Root
          error={read(text) === 'wrong' ? 'Enter an amount up to 100, such as 5.00.' : undefined}
        >
          <Field.Label>Tip amount</Field.Label>
          <Field.Control
            inputMode="decimal"
            autoComplete="off"
            value={text}
            onChange={({ target }) => {
              setText(target.value);
              onTip(read(target.value));
            }}
          />
          <Field.Error />
        </Field.Root>
      ) : null}
    </>
  );
}
