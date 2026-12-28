import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { isProblem, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { formatMoney, majorUnits } from '@demo/ui/money';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useForm, useWatch } from 'react-hook-form';
import { backoffice } from '../../shared/api';
import { capitalized } from '../../shared/dates';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';
import { refundReasons } from './order-names';
import { orderQuery, ordersKey, type Order } from './orders-query';
import {
  emptyRefund,
  kindsOf,
  leftOf,
  offered,
  quantityLeftIn,
  refundSchema,
  toRequest,
  type RefundRequest,
  type RefundValues,
} from './refund-form';

type Preview = BackofficeSchemas['OrderRefundPreviewResponse'];

/** A refund that was worked out and waits for a yes. Sending it again with the same key gives the money back only once. */
interface Asked {
  body: RefundRequest;
  etag: string;
  key: string;
  preview: Preview;
}

const kindNames: Record<RefundValues['kind'], string> = {
  full: 'Everything left',
  lines: 'Some items',
  amount: 'An amount',
};

const formFields: Record<string, keyof RefundValues> = {
  kind: 'kind',
  lines: 'kind',
  amount: 'amount',
  tip: 'tip',
  reason: 'reason',
  note: 'note',
  cancelOrder: 'cancel',
};

/** Focuses the element once, when it mounts, since the button that brought it is gone. */
const focusOnMount = (node: HTMLElement | null) => node?.focus();

/**
 * Gives money back for a paid order, and cancels one nobody has started on. It first shows what the server would give back.
 * What came of it stays when nothing is left to give back.
 */
export function GiveBack({ order }: { order: Order }) {
  const { id, storeId, total, etag, canRefund, canCancel } = order;
  const { currency } = total;
  const left = leftOf(order);
  const quantityLeft = quantityLeftIn(order);
  const queryClient = useQueryClient();
  const [isOpen, setOpen] = useState(false);
  const [givenUp, setGivenUp] = useState(false);
  const [asked, setAsked] = useState<Asked>();
  const [isSending, setSending] = useState(false);
  const [outcome, setOutcome] = useState<{ text: string; failed: boolean }>();
  // The version a refund without an answer was sent for: until the order is looked at again, nothing newer is accepted.
  const [unsureOf, setUnsureOf] = useState<string>();
  const check = zodResolver(refundSchema(left));
  const form = useForm<RefundValues>({
    resolver: (values, context, options) => check(offered(values, left), context, options),
    defaultValues: emptyRefund,
  });
  const { save, stale, reload } = useSave(form, {
    formField: (field) => formFields[field],
    fallback: "Couldn't give it back. Try again.",
    refreshes: ordersKey(storeId),
  });
  const { errors, isSubmitting } = form.formState;
  const [chosen, quantities] = useWatch({ control: form.control, name: ['kind', 'quantities'] });
  const kinds = kindsOf(left);
  const kind = kinds.includes(chosen) ? chosen : 'full';
  const lookedAt = unsureOf ?? etag;
  const path = { storeId, orderId: id };

  const preview = form.handleSubmit((values) => {
    const body = toRequest(
      { ...values, cancel: canCancel && (values.cancel || !canRefund) },
      currency,
    );
    return save(
      () =>
        backoffice.POST('/api/backoffice/stores/{storeId}/orders/{orderId}/refunds/preview', {
          params: { path, header: { 'If-Match': lookedAt } },
          body,
        }),
      (shown) => {
        setAsked({ body, etag: lookedAt, key: crypto.randomUUID(), preview: shown });
        return Promise.resolve();
      },
      unreachableMessage,
    );
  });

  async function give({ body, etag, key, preview }: Asked) {
    form.clearErrors();
    setSending(true);
    await save(
      async () => {
        setUnsureOf(etag);
        const result = await backoffice.POST(
          '/api/backoffice/stores/{storeId}/orders/{orderId}/refunds',
          { params: { path, header: { 'If-Match': etag, 'Idempotency-Key': key } }, body },
        );
        const { status, ok } = result.response;
        if (status >= 500 || isProblem(result.error, 'idempotency.in_progress')) {
          // It may have been done, or is being done, so only the same key may follow.
          throw new Error(`No clear answer to a refund: ${status}.`);
        }

        if (!ok && status !== 429) {
          // Refused, so there is something to change first.
          setAsked(undefined);
          setUnsureOf(undefined);
        }

        return result;
      },
      async (saved) => {
        queryClient.setQueryData(orderQuery(storeId, id, saved.etag).queryKey, saved);
        await queryClient.invalidateQueries({ queryKey: ordersKey(storeId) });
        form.reset();
        setAsked(undefined);
        setUnsureOf(undefined);
        setOpen(false);
        setOutcome(outcomeOf(body, preview, saved));
      },
      'No clear answer came back. It is safe to send it again: the money goes back only once.',
    );
    setSending(false);
  }

  function show(fresh: Order) {
    queryClient.setQueryData(orderQuery(storeId, id, fresh.etag).queryKey, fresh);
    void queryClient.invalidateQueries({ queryKey: ordersKey(storeId) });
    setUnsureOf(undefined);
    const { reason, note } = form.getValues();
    form.reset();
    form.setValue('reason', reason);
    form.setValue('note', note);
    return true;
  }

  const action = canRefund ? 'Give money back' : 'Cancel this order';

  return (
    <>
      {outcome ? <Outcome {...outcome} /> : null}
      <FormProblem message={errors.root?.message} />
      {(canRefund || canCancel) && !isOpen ? (
        <Button
          variant="secondary"
          ref={givenUp ? focusOnMount : undefined}
          className="shrink-0 self-start"
          onClick={() => {
            setGivenUp(false);
            setOutcome(undefined);
            setOpen(true);
          }}
        >
          {action}
        </Button>
      ) : null}
      {isOpen && asked ? (
        <Review
          order={order}
          asked={asked}
          isSending={isSending}
          onGive={() => void give(asked)}
          onChange={() => {
            form.clearErrors();
            setAsked(undefined);
          }}
        />
      ) : null}
      {(canRefund || canCancel) && isOpen && !asked ? (
        <form
          noValidate
          aria-labelledby="give-back"
          onSubmit={(event) => void preview(event)}
          className="border-border flex flex-col gap-4 border-t pt-4"
        >
          <h3
            id="give-back"
            ref={focusOnMount}
            tabIndex={-1}
            className="text-sm font-semibold outline-none"
          >
            {action}
          </h3>
          {stale ? (
            <StaleBanner
              thing="order"
              onReload={() =>
                void reload(orderQuery(storeId, id, undefined), show, 'This order is gone.')
              }
            />
          ) : null}
          {canRefund ? (
            <fieldset
              className="flex flex-col gap-2 text-sm"
              aria-describedby={errors.kind ? 'give-back-kind' : undefined}
            >
              <legend className="sr-only">What goes back</legend>
              {kinds.map((value) => (
                <label key={value} className="flex items-center gap-2">
                  <input
                    type="radio"
                    className="size-5"
                    value={value}
                    {...form.register('kind', { onChange: () => form.clearErrors() })}
                  />
                  {kindNames[value]}
                  {value === 'full'
                    ? `, ${formatMoney({ amount: left.amount + left.tip, currency })}`
                    : null}
                </label>
              ))}
              {errors.kind ? (
                <p id="give-back-kind" className="text-sm text-red-700">
                  {errors.kind.message}
                </p>
              ) : null}
            </fieldset>
          ) : (
            <p className="text-sm">All of its money went back before.</p>
          )}
          {canRefund && kind === 'full' && canCancel ? (
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" className="size-5" {...form.register('cancel')} />
              Cancel the order too
            </label>
          ) : null}
          {canRefund && kind === 'lines'
            ? left.lines
                .filter(({ comboId }) => comboId === null || !Number(quantities[comboId] ?? 0))
                .map(({ id: lineId, comboId, name, quantity }) => {
                  const combo = order.lines.find((line) => line.id === comboId);
                  const options = order.lines.find((line) => line.id === lineId)?.options ?? [];
                  const parts = order.lines.filter(
                    (line) => line.parentLineId === lineId && quantityLeft(line) > 0,
                  );
                  const isCombo = order.lines.some((line) => line.parentLineId === lineId);
                  return (
                    <Field.Root key={lineId}>
                      <Field.Label>
                        {combo
                          ? `${numbered({ id: lineId, name }, order)} (from ${numbered(combo, order)})`
                          : isCombo
                            ? numbered({ id: lineId, name }, order)
                            : name}
                      </Field.Label>
                      <Field.Select {...form.register(`quantities.${lineId}`)}>
                        {Array.from({ length: quantity + 1 }, (_, count) => (
                          <option key={count} value={count}>
                            {count}
                          </option>
                        ))}
                      </Field.Select>
                      {parts.length > 0 || options.length > 0 ? (
                        <Field.Hint>
                          {[
                            ...options,
                            ...(parts.length > 0
                              ? [
                                  `Goes back with what is left of its parts: ${parts.map(withOptions).join(', ')}`,
                                ]
                              : []),
                          ].join('. ')}
                        </Field.Hint>
                      ) : null}
                    </Field.Root>
                  );
                })
            : null}
          {canRefund && kind === 'amount' ? (
            <Field.Root error={errors.amount?.message}>
              <Field.Label>{`Amount (${currency})`}</Field.Label>
              <Field.Control inputMode="decimal" autoComplete="off" {...form.register('amount')} />
              <Field.Hint>{`Tax included, up to ${majorUnits(left.amount)}.`}</Field.Hint>
              <Field.Error />
            </Field.Root>
          ) : null}
          {canRefund && kind !== 'full' && left.tip > 0 ? (
            <Field.Root error={errors.tip?.message}>
              <Field.Label>{`Of the tip (${currency})`}</Field.Label>
              <Field.Control inputMode="decimal" autoComplete="off" {...form.register('tip')} />
              <Field.Hint>{`Optional, up to ${majorUnits(left.tip)}.`}</Field.Hint>
              <Field.Error />
            </Field.Root>
          ) : null}
          <Field.Root error={errors.reason?.message}>
            <Field.Label>Why</Field.Label>
            <Field.Select {...form.register('reason')}>
              <option value="">Choose…</option>
              {Object.entries(refundReasons).map(([value, name]) => (
                <option key={value} value={value}>
                  {name}
                </option>
              ))}
            </Field.Select>
            <Field.Error />
          </Field.Root>
          {/* A note on an order whose details were erased wouldn't be kept. */}
          {order.detailsErased ? null : (
            <Field.Root error={errors.note?.message}>
              <Field.Label>Note</Field.Label>
              <Field.Control autoComplete="off" maxLength={160} {...form.register('note')} />
              <Field.Hint>Optional, for your team. The customer doesn&rsquo;t see it.</Field.Hint>
              <Field.Error />
            </Field.Root>
          )}
          <div className="flex flex-wrap gap-3">
            <Button type="submit" disabled={isSubmitting || stale}>
              {isSubmitting ? 'Working it out…' : canRefund ? 'See what goes back' : 'Next'}
            </Button>
            <Button
              variant="ghost"
              onClick={() => {
                form.reset();
                setGivenUp(true);
                setOpen(false);
              }}
            >
              Never mind
            </Button>
          </div>
        </form>
      ) : null}
    </>
  );
}

/** What the server would give back, before it is sent. */
function Review({
  order,
  asked: { body, preview },
  isSending,
  onGive,
  onChange,
}: {
  order: Order;
  asked: Asked;
  isSending: boolean;
  onGive: () => void;
  onChange: () => void;
}) {
  const { amount, tax, tip, lines } = preview;
  const { currency } = amount;
  const card = order.payments.find(({ state }) => state === 'succeeded');
  // All that was left of a combo can be its row, when its parts went back before.
  const gone = new Set(
    order.lines
      .filter(
        ({ kind, id, total, discount }) =>
          kind === 'combo' &&
          total.amount > discount.amount &&
          lines.some((back) => back.lineId === id && back.amount.amount === 0),
      )
      .map(({ id }) => id),
  );
  const listed = new Set(lines.map(({ lineId }) => lineId).filter((id) => !gone.has(id)));
  /** The line's name, and which combo it is of when that doesn't go back with it. */
  const nameIn = (line: Order['lines'][number]) => {
    const combo = order.lines.find(({ id }) => id === line.parentLineId);
    return line.kind === 'combo'
      ? withOptions({ ...line, name: numbered(line, order) })
      : combo && !listed.has(combo.id)
        ? `${withOptions({ ...line, name: numbered(line, order) })}, from ${numbered(combo, order)}`
        : withOptions(line);
  };
  const backs = lines.map((back) => {
    const line = order.lines.find(({ id }) => id === back.lineId);
    // A combo's amount has those of its parts in it.
    const isInCombo = line?.parentLineId != null && listed.has(line.parentLineId);
    return { ...back, name: line ? nameIn(line) : '', isInCombo };
  });
  const items = backs.filter(({ lineId, quantity }) => quantity > 0 && !gone.has(lineId));
  const off = backs
    .filter(({ quantity, isInCombo }) => quantity === 0 && !isInCombo)
    .reduce((sum, line) => sum + line.amount.amount, 0);
  const cancels = body.cancelOrder ?? false;
  const money = formatMoney(amount);

  return (
    <section
      aria-labelledby="goes-back"
      className="border-border flex flex-col gap-4 border-t pt-4 text-sm"
    >
      <h3 id="goes-back" ref={focusOnMount} tabIndex={-1} className="font-semibold outline-none">
        This goes back
      </h3>
      {amount.amount === 0 ? (
        <p>No money is left to go back.</p>
      ) : (
        <dl className="grid grid-cols-[1fr_auto] gap-x-4 gap-y-1 [&>dd]:text-right">
          {items.map(({ lineId, quantity, name, isInCombo, amount: part }) =>
            isInCombo ? (
              <dd key={lineId} className="col-span-2 pl-4 text-left! break-words">
                {`${quantity} × ${name}`}
              </dd>
            ) : (
              <Part key={lineId} name={`${quantity} × ${name}`} amount={part} />
            ),
          )}
          {off > 0 ? <Part name="Off the order" amount={{ amount: off, currency }} /> : null}
          {tip.amount > 0 ? <Part name="Tip" amount={tip} /> : null}
          <dt className="font-semibold">Total</dt>
          <dd className="font-semibold">{money}</dd>
          <dt className="text-muted-foreground">Tax in it</dt>
          <dd className="text-muted-foreground">{formatMoney(tax)}</dd>
        </dl>
      )}
      {amount.amount > 0 && card?.cardLast4 ? (
        <p>{`To the ${card.cardBrand ? `${capitalized(card.cardBrand)} ` : ''}card ending in ${card.cardLast4}.`}</p>
      ) : null}
      {cancels ? <p>The order is cancelled, and nobody makes it.</p> : null}
      <div className="flex flex-wrap gap-3">
        <Button disabled={isSending} onClick={onGive}>
          {isSending
            ? 'Sending…'
            : amount.amount === 0
              ? 'Cancel the order'
              : cancels
                ? `Cancel the order and give back ${money}`
                : `Give back ${money}`}
        </Button>
        <Button variant="ghost" disabled={isSending} onClick={onChange}>
          Change
        </Button>
      </div>
    </section>
  );
}

function Part({ name, amount }: { name: string; amount: Preview['amount'] }) {
  return (
    <>
      <dt className="min-w-0 break-words">{name}</dt>
      <dd>{formatMoney(amount)}</dd>
    </>
  );
}

function Outcome({ text, failed }: { text: string; failed: boolean }) {
  return failed ? (
    <div ref={focusOnMount} tabIndex={-1} className="outline-none">
      <Banner.Danger>{text}</Banner.Danger>
    </div>
  ) : (
    <p ref={focusOnMount} role="status" tabIndex={-1} className="text-sm font-medium outline-none">
      {text}
    </p>
  );
}

/** What to say once the server has the refund: the provider may still refuse it, or has already. */
function outcomeOf(body: RefundRequest, { amount }: Preview, saved: Order) {
  const cancelled = body.cancelOrder ? 'The order is cancelled. ' : '';
  const money = formatMoney(amount);
  if (amount.amount === 0) {
    return { text: cancelled.trim(), failed: false };
  }

  switch (saved.refunds.at(-1)?.status) {
    case 'failed':
      return {
        text: `${cancelled}The payment provider refused, so nothing went back.`,
        failed: true,
      };
    case 'pending':
      return {
        text: `${cancelled}${money} is on its way back. The payment provider still has to confirm it.`,
        failed: false,
      };
    default:
      return { text: `${cancelled}${money} went back to the customer.`, failed: false };
  }
}

/** Tells two of the same combo in an order apart, or two of the same part in a combo, as they can cost other amounts. */
function numbered({ id, name }: Pick<Order['lines'][number], 'id' | 'name'>, { lines }: Order) {
  const { kind, parentLineId } = lines.find((line) => line.id === id) ?? {};
  const same = lines.filter(
    (line) => line.kind === kind && line.parentLineId === parentLineId && line.name === name,
  );
  return same.length > 1
    ? `${name}, ${same.findIndex((line) => line.id === id) + 1} of ${same.length}`
    : name;
}

/** Tells two lines of the same dish apart. */
const withOptions = ({ name, options }: Pick<Order['lines'][number], 'name' | 'options'>) =>
  options.length > 0 ? `${name} (${options.join(', ')})` : name;
