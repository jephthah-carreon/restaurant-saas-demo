import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { formatMoney } from '@demo/ui/money';
import { useQuery } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { capitalized, shortDateTime, zonedDateTime } from '../../shared/dates';
import { CancelUnpaid } from './cancel-unpaid';
import { GiveBack } from './give-back';
import { paymentStates, reasonNames, refundStates, statusNames, typeNames } from './order-names';
import { orderQuery, type Order, type Refund } from './orders-query';
import { PartOf } from './part-of';
import { TakeOff } from './take-off';

/** Everything about one order, inside a dialog. */
export function OrderDetails({
  storeId,
  orderId,
  number,
  version,
}: {
  storeId: string;
  orderId: string;
  number: number;
  version: string | undefined;
}) {
  const { data, isError, refetch } = useQuery(orderQuery(storeId, orderId, version));

  return (
    <>
      <Dialog.Title>Order {number}</Dialog.Title>
      {data ? (
        <>
          {isError ? (
            <Banner.Warning>
              Couldn&rsquo;t read this order again. It can have changed since.
            </Banner.Warning>
          ) : null}
          <Details order={data} />
          <TakeOff key={`off-${orderId}`} order={data} />
          <CancelUnpaid key={`cancel-${orderId}`} order={data} />
          <GiveBack key={`back-${orderId}`} order={data} />
        </>
      ) : null}
      {!data && !isError ? <p role="status">Loading…</p> : null}
      {!data && isError ? (
        <>
          <Banner.Danger>This order didn&rsquo;t load.</Banner.Danger>
          <Button variant="secondary" onClick={() => void refetch()}>
            Try again
          </Button>
        </>
      ) : null}
      <Dialog.Close render={<Button variant="secondary" className="shrink-0 self-end" />}>
        Close
      </Dialog.Close>
    </>
  );
}

function Details({ order }: { order: Order }) {
  const { customer, address } = order;
  const place = address
    ? [address.line1, address.line2, address.city, address.region, address.postalCode]
        .filter(Boolean)
        .join(', ')
    : null;

  return (
    <div className="flex flex-col gap-4 text-sm">
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
        <Fact name="Status">{statusNames[order.status]}</Fact>
        <Fact name="Type">{typeNames[order.type]}</Fact>
        <Fact name="Placed">{shortDateTime(order.placedAt)}</Fact>
        {order.pickupAt ? <Fact name="Pickup">{zonedDateTime(order.pickupAt)}</Fact> : null}
        {order.tableNumber ? <Fact name="Table">{order.tableNumber}</Fact> : null}
        {customer.name ? <Fact name="Customer">{customer.name}</Fact> : null}
        {customer.phone ? <Fact name="Phone">{customer.phone}</Fact> : null}
        {customer.email ? <Fact name="Email">{customer.email}</Fact> : null}
        {place ? <Fact name="Address">{place}</Fact> : null}
        {order.instructions ? <Fact name="Instructions">{order.instructions}</Fact> : null}
      </dl>
      {order.detailsErased ? <p>The customer&rsquo;s details were erased.</p> : null}
      <ul className="flex flex-col gap-1">
        {order.lines.map((line) => (
          <li
            key={line.id}
            className={`flex justify-between gap-4 ${line.parentLineId ? 'pl-4' : ''}`}
          >
            <span className="min-w-0">
              {line.quantity} × {line.name}
              <PartOf line={line} lines={order.lines} />
              {line.options.length > 0 ? (
                <span className="text-muted-foreground block">{line.options.join(', ')}</span>
              ) : null}
            </span>
            {line.kind === 'comboPart' ? null : <span>{formatMoney(line.total)}</span>}
          </li>
        ))}
      </ul>
      <dl className="grid grid-cols-[1fr_auto] gap-x-4 gap-y-1 [&>dd]:text-right">
        <Fact name="Subtotal">{formatMoney(order.subtotal)}</Fact>
        {order.charges.amount > 0 ? <Fact name="Charges">{formatMoney(order.charges)}</Fact> : null}
        {order.discounts.map(({ code, reason, amount }, index) => (
          <Fact key={index} name={code || reason ? `Discount (${code ?? reason})` : 'Discount'}>
            −{formatMoney(amount)}
          </Fact>
        ))}
        {order.taxes.map((tax) => (
          <Fact key={tax.name} name={order.pricesIncludeTax ? `${tax.name} (included)` : tax.name}>
            {formatMoney(tax.amount)}
          </Fact>
        ))}
        {order.tip.amount > 0 ? <Fact name="Tip">{formatMoney(order.tip)}</Fact> : null}
        <Fact name="Total">
          <strong>{formatMoney(order.total)}</strong>
        </Fact>
        {order.refunded.amount > 0 ? (
          <Fact name="Refunded">{formatMoney(order.refunded)}</Fact>
        ) : null}
      </dl>
      <Payments order={order} />
      <Refunds refunds={order.refunds} />
      <h3 className="font-semibold">What happened</h3>
      <ol className="flex flex-col gap-1">
        {order.history.map((step) => (
          <li key={`${step.to} ${String(step.at)}`}>
            {shortDateTime(step.at)}: {statusNames[step.to]}
            {step.actorName ? ` by ${step.actorName}` : ''}
          </li>
        ))}
      </ol>
    </div>
  );
}

function Payments({ order }: { order: Order }) {
  const shown = order.payments.filter(({ state }) => paymentStates[state]);
  return shown.length > 0 ? (
    <>
      <h3 id="order-payments" className="font-semibold">
        Payment
      </h3>
      <ul aria-labelledby="order-payments" className="flex flex-col gap-1">
        {shown.map(({ state, amount, method, cardBrand, cardLast4, paidAt }, index) => (
          <li key={index} className="flex justify-between gap-4">
            <span className="min-w-0">
              {cardLast4
                ? `${capitalized(cardBrand ?? 'card')} ending in ${cardLast4}`
                : capitalized(method ?? 'payment')}
              <span className="text-muted-foreground block">
                {paymentStates[state]}
                {paidAt ? `, ${shortDateTime(paidAt)}` : ''}
              </span>
            </span>
            <span>{formatMoney(amount)}</span>
          </li>
        ))}
      </ul>
    </>
  ) : null;
}

function Refunds({ refunds }: { refunds: Refund[] }) {
  return refunds.length > 0 ? (
    <>
      <h3 id="order-refunds" className="font-semibold">
        Money given back
      </h3>
      <ul aria-labelledby="order-refunds" className="flex flex-col gap-2">
        {refunds.map(({ id, status, amount, reason, note, at, byName }) => (
          <li key={id} className="flex justify-between gap-4">
            <span className="min-w-0 break-words">
              <strong className={status === 'failed' ? 'text-red-700' : undefined}>
                {refundStates[status]}
              </strong>
              , {shortDateTime(at)}
              <span className="text-muted-foreground block">
                {reasonNames[reason]}
                {byName ? `, by ${byName}` : ''}
              </span>
              {note ? <span className="text-muted-foreground block">{note}</span> : null}
              {status === 'failed' ? (
                <span className="block">
                  {reason === 'unusedPayment'
                    ? 'The customer still has to get this money. Give it back at the payment provider.'
                    : 'Nothing went back. Try again, or give it back at the payment provider.'}
                </span>
              ) : null}
            </span>
            <span>{formatMoney(amount)}</span>
          </li>
        ))}
      </ul>
    </>
  ) : null;
}

function Fact({ name, children }: { name: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-muted-foreground">{name}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </>
  );
}
