import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { useSuspenseQuery } from '@tanstack/react-query';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { shortDay } from '../../shared/dates';
import { useChanges } from '../../shared/use-changes';
import { PromoCodeForm } from './promo-code-form';
import { maxPromoCodes, promoCodesQuery, type PromoCode } from './promo-codes-query';

/** The codes customers can enter at checkout, in every store. */
export function PromoCodesPage() {
  const { data } = useSuspenseQuery(promoCodesQuery());
  const { promoCodes, currency, canChange, readOnlyReason } = data;
  const { opened, open, announce, done, change, busy, feedback, dialog } = useChanges<{
    promoCode: PromoCode | null;
  }>(promoCodesQuery().queryKey);

  async function archive({ id, code, etag }: PromoCode) {
    const params = { path: { promoCodeId: id }, header: { 'If-Match': etag } };
    const result = await change(
      () => backoffice.DELETE('/api/backoffice/promo-codes/{promoCodeId}', { params }),
      "Couldn't archive the code. Try again.",
    );
    if (result) {
      announce(`${code} archived.`);
    }
  }

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Promo codes</h1>
      <p>
        Customers enter a code at checkout to get money off their items. It works in every store.
      </p>
      {readOnlyReason ? <Banner.Info>{readOnlyReason}</Banner.Info> : null}
      {feedback}
      {!canChange ? null : promoCodes.length >= maxPromoCodes ? (
        <p>There is room for {maxPromoCodes} codes. Archive one to add another.</p>
      ) : (
        <div>
          <Button disabled={busy} onClick={() => open({ promoCode: null })}>
            Add a promo code
          </Button>
        </div>
      )}
      {promoCodes.length === 0 ? (
        <p>There are no promo codes yet.</p>
      ) : (
        <ul className="border-border divide-border flex flex-col divide-y rounded-md border">
          {promoCodes.map((promoCode) => {
            const { id, code } = promoCode;
            return (
              <li
                key={id}
                aria-labelledby={`promo-code-${id}`}
                className="flex flex-wrap items-center gap-3 p-3"
              >
                <Summary promoCode={promoCode} />
                {canChange && promoCode.canChange ? (
                  <div className="flex flex-wrap gap-2">
                    <Button
                      variant="secondary"
                      aria-label={`Edit ${code}`}
                      disabled={busy}
                      onClick={() => open({ promoCode })}
                    >
                      Edit
                    </Button>
                    <ConfirmButton
                      title={`Archive ${code}?`}
                      description="It stops working at once. Orders that used it keep their discount."
                      confirm="Archive code"
                      aria-label={`Archive ${code}`}
                      disabled={busy}
                      onConfirm={() => void archive(promoCode)}
                    >
                      Archive
                    </ConfirmButton>
                  </div>
                ) : null}
              </li>
            );
          })}
        </ul>
      )}
      {dialog(
        opened ? (
          <PromoCodeForm
            promoCode={opened.promoCode}
            currency={currency}
            onSaved={({ code }) => done(`${code} ${opened.promoCode ? 'saved' : 'added'}.`)}
          />
        ) : null,
      )}
    </div>
  );
}

function Summary({ promoCode }: { promoCode: PromoCode }) {
  const { id, code, percent, amountOff, minimumOrder, canChange } = promoCode;
  const off = amountOff ? formatMoney(amountOff) : `${percent}%`;
  const days = daysOf(promoCode);
  return (
    <div className="min-w-48 flex-1">
      <h2 id={`promo-code-${id}`} className="font-medium wrap-break-word">
        {code}
      </h2>
      <p className="text-sm">
        {minimumOrder ? `${off} off orders of ${formatMoney(minimumOrder)} or more` : `${off} off`}
      </p>
      {days ? <p className="text-sm">{days}</p> : null}
      <p className="text-muted-foreground text-sm">{usesOf(promoCode)}</p>
      {canChange ? null : (
        <p className="text-muted-foreground text-sm">Came with the demo, so it stays as it is.</p>
      )}
    </div>
  );
}

function daysOf({ startsOn, endsOn }: PromoCode) {
  if (startsOn && endsOn) {
    return startsOn === endsOn
      ? `Only on ${shortDay(startsOn)}`
      : `${shortDay(startsOn)} to ${shortDay(endsOn)}`;
  }

  return startsOn ? `From ${shortDay(startsOn)}` : endsOn ? `Until ${shortDay(endsOn)}` : null;
}

function usesOf({ used, maxUses }: PromoCode) {
  if (maxUses !== null) {
    return `Used ${used} of ${maxUses} ${maxUses === 1 ? 'time' : 'times'}`;
  }

  return used === 0 ? 'Not used yet' : used === 1 ? 'Used once' : `Used ${used} times`;
}
