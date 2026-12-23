import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { useState } from 'react';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { shortDay } from '../../shared/dates';
import { StorePage } from '../../shared/store-page';
import { useChanges } from '../../shared/use-changes';
import { ReceiptForm } from './receipt-form';
import { TaxRateForm } from './tax-rate-form';
import {
  taxesQuery,
  taxKinds,
  type ReceiptText,
  type StoreTax,
  type StoreTaxes,
  type TaxRate,
} from './taxes-query';

/** What the store picked in the store switcher charges in tax, and the changes waiting for their date. */
export function TaxesPage() {
  return (
    <StorePage
      heading="Taxes"
      prompt="Taxes are set store by store. Choose a store."
      query={taxesQuery}
    >
      {(taxes) => <TaxEditor taxes={taxes} />}
    </StorePage>
  );
}

function TaxEditor({ taxes }: { taxes: StoreTaxes }) {
  const { storeId, storeName, canChange, etag } = taxes;
  const { opened, open, announce, done, change, busy, feedback, dialog } = useChanges<
    StoreTax | 'receipts'
  >(taxesQuery(storeId).queryKey);
  const header = { 'If-Match': etag };

  async function applyPreset(key: string, name: string) {
    const result = await change(
      () =>
        backoffice.PUT('/api/backoffice/stores/{storeId}/taxes/preset', {
          params: { path: { storeId }, header },
          body: { preset: key },
        }),
      "Couldn't use the preset. Try again.",
    );
    if (result) {
      announce(`${storeName} now uses the ${name} preset.`);
    }
  }

  async function cancel({ name }: StoreTax, { id }: TaxRate) {
    const result = await change(
      () =>
        backoffice.DELETE('/api/backoffice/stores/{storeId}/taxes/rates/{taxComponentId}', {
          params: { path: { storeId, taxComponentId: id }, header },
        }),
      "Couldn't cancel the change. Try again.",
    );
    if (result) {
      announce(`${name} change cancelled.`);
    }
  }

  return (
    <>
      <Banner.Info>{taxes.notice}</Banner.Info>
      <p>
        {taxes.pricesIncludeTax
          ? 'Menu prices already include tax.'
          : 'Tax is added to menu prices when a customer pays.'}
      </p>
      {taxes.readOnlyReason ? <Banner.Info>{taxes.readOnlyReason}</Banner.Info> : null}
      {feedback}
      {taxes.taxes.length === 0 ? (
        <p>
          This store charges no tax yet.
          {canChange
            ? taxes.presets.length > 0
              ? ' Start from a preset below.'
              : " No preset fits this store's market and currency."
            : ''}
        </p>
      ) : (
        <ul className="border-border divide-border flex flex-col divide-y rounded-md border">
          {taxes.taxes.map((tax) => (
            <TaxRow
              key={tax.code}
              tax={tax}
              canChange={canChange}
              busy={busy}
              onChange={() => open(tax)}
              onCancel={(rate) => void cancel(tax, rate)}
            />
          ))}
        </ul>
      )}
      {taxes.receipt ? (
        <Receipts
          receipt={taxes.receipt}
          pageReason={taxes.readOnlyReason}
          busy={busy}
          onChange={() => open('receipts')}
        />
      ) : null}
      {canChange && taxes.presets.length > 0 ? (
        <PresetPicker
          presets={taxes.presets}
          replaces={taxes.taxes.length > 0}
          busy={busy}
          onApply={(key, name) => void applyPreset(key, name)}
        />
      ) : null}
      {dialog(
        opened === 'receipts' ? (
          <ReceiptForm taxes={taxes} onSaved={() => done('Receipts saved.')} />
        ) : opened ? (
          <TaxRateForm taxes={taxes} tax={opened} onSaved={() => done(`${opened.name} saved.`)} />
        ) : null,
      )}
    </>
  );
}

function TaxRow({
  tax,
  canChange,
  busy,
  onChange,
  onCancel,
}: {
  tax: StoreTax;
  canChange: boolean;
  busy: boolean;
  onChange: () => void;
  onCancel: (rate: TaxRate) => void;
}) {
  const { code, name, current, scheduled } = tax;
  const headingId = `tax-${code}`;
  return (
    <li aria-labelledby={headingId} className="flex flex-col gap-2 p-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-48 flex-1">
          <h2 id={headingId} className="font-medium">
            {name}
          </h2>
          {current ? <RateText rate={current} /> : <p>Not charged yet.</p>}
        </div>
        {canChange ? (
          <Button
            variant="secondary"
            aria-label={`Change ${name}`}
            disabled={busy}
            onClick={onChange}
          >
            Change
          </Button>
        ) : null}
      </div>
      {scheduled.map((rate) => (
        <div
          key={rate.id}
          className="border-border flex flex-wrap items-start justify-between gap-3 border-l-4 pl-3"
        >
          <div className="min-w-48 flex-1">
            <RateText rate={rate} starts={shortDay(rate.from)} />
          </div>
          {canChange ? (
            <Button
              variant="ghost"
              aria-label={`Cancel ${name} change from ${shortDay(rate.from)}`}
              focusableWhenDisabled
              disabled={busy}
              onClick={() => onCancel(rate)}
            >
              Cancel change
            </Button>
          ) : null}
        </div>
      ))}
    </li>
  );
}

/** What receipts say. `pageReason` is already shown for the whole page. */
function Receipts({
  receipt: { title, taxIdLabel, taxId, canChange, readOnlyReason },
  pageReason,
  busy,
  onChange,
}: {
  receipt: ReceiptText;
  pageReason: string | null;
  busy: boolean;
  onChange: () => void;
}) {
  return (
    <section aria-labelledby="receipts" className="flex flex-col items-start gap-3">
      <h2 id="receipts" className="text-xl font-semibold">
        Receipts
      </h2>
      <dl className="grid grid-cols-[auto_1fr] gap-x-6 gap-y-1">
        <dt className="text-muted-foreground">Title</dt>
        <dd className="min-w-0 wrap-break-word">{title}</dd>
        {taxIdLabel === null ? null : (
          <>
            <dt className="text-muted-foreground">{taxIdLabel}</dt>
            <dd className="tabular-nums">{taxId ?? 'Not entered'}</dd>
          </>
        )}
      </dl>
      {readOnlyReason !== null && readOnlyReason !== pageReason ? (
        <Banner.Info>{readOnlyReason}</Banner.Info>
      ) : null}
      {canChange ? (
        <Button variant="secondary" disabled={busy} onClick={onChange}>
          Change receipts
        </Button>
      ) : null}
    </section>
  );
}

function RateText({ rate, starts }: { rate: TaxRate; starts?: string }) {
  const { percent, appliesTo, sourceUrl, checkedOn } = rate;
  const kinds = taxKinds.filter(({ id }) => appliesTo.includes(id)).map(({ name }) => name);
  return (
    <>
      <p>
        <span className="font-medium tabular-nums">{percent}%</span>
        {` on ${kinds.join(', ').toLowerCase()}${starts ? ` from ${starts}` : ''}. `}
      </p>
      <p className="text-muted-foreground text-sm">
        {checkedOn ? `Checked on ${shortDay(checkedOn)}. ` : 'Entered by the restaurant.'}
        {sourceUrl ? (
          <a
            href={sourceUrl}
            target="_blank"
            rel="noreferrer"
            aria-label={`Source of the ${percent}% rate`}
            className="underline"
          >
            Source
          </a>
        ) : null}
      </p>
    </>
  );
}

function PresetPicker({
  presets,
  replaces,
  busy,
  onApply,
}: {
  presets: StoreTaxes['presets'];
  replaces: boolean;
  busy: boolean;
  onApply: (key: string, name: string) => void;
}) {
  const [picked, setPicked] = useState(presets[0]?.key);
  const preset = presets.find(({ key }) => key === picked) ?? presets[0];

  return preset ? (
    <section aria-labelledby="tax-presets" className="flex flex-col items-start gap-3">
      <h2 id="tax-presets" className="text-xl font-semibold">
        Presets
      </h2>
      <Field.Root>
        <Field.Label>Preset</Field.Label>
        <Field.Select value={preset.key} onChange={(event) => setPicked(event.target.value)}>
          {presets.map(({ key, name }) => (
            <option key={key} value={key}>
              {name}
            </option>
          ))}
        </Field.Select>
      </Field.Root>
      <ConfirmButton
        title={`Use the ${preset.name} preset?`}
        description={
          replaces
            ? "The preset's rates apply from today. They replace this store's rates and scheduled changes; past sales are unchanged."
            : 'The store charges these taxes from today.'
        }
        disabled={busy}
        onConfirm={() => onApply(preset.key, preset.name)}
      >
        Use preset
      </ConfirmButton>
    </section>
  ) : null;
}
