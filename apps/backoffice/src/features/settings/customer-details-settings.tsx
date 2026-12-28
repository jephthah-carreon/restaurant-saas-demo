import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import type { BackofficeSchemas } from '@demo/api-client/backoffice';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { queryOptions, useQueryClient, useSuspenseQuery } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { useForm, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { backoffice, read } from '../../shared/api';
import { shortDate } from '../../shared/dates';
import { FormProblem, StaleBanner, useSave } from '../../shared/use-save';

type Settings = BackofficeSchemas['CustomerDetailsSettingsResponse'];
type Preview = BackofficeSchemas['CustomerDetailsPreviewResponse'];

export function customerDetailsSettingsQuery() {
  return queryOptions({
    queryKey: ['settings', 'customer-details'] as const,
    queryFn: async () => read(await backoffice.GET('/api/backoffice/settings/customer-details')),
    // The form starts from what is read first, so opening the page again must not start from an old setting.
    gcTime: 0,
  });
}

// The API's rule.
const daysMessage = 'Enter from 30 to 3650 days.';
const days = z
  .string()
  .trim()
  .regex(/^\d+$/, daysMessage)
  .transform(Number)
  .pipe(z.number().min(30, daysMessage).max(3650, daysMessage));

const schema = z.discriminatedUnion('after', [
  z.object({ after: z.literal('never'), keepDays: z.string() }),
  z.object({ after: z.literal('days'), keepDays: days }),
]);

type Values = z.input<typeof schema>;
type Output = z.output<typeof schema>;

const valuesOf = ({ keepDays }: Settings): Values => ({
  after: keepDays === null ? 'never' : 'days',
  keepDays: String(keepDays ?? 365),
});

const focusOnMount = (node: HTMLElement | null) => node?.focus();

/** How long customers' details stay on orders; what a shorter time empties is shown before it is saved. */
export function CustomerDetailsSettings() {
  const { data: settings } = useSuspenseQuery(customerDetailsSettingsQuery());
  const [announcement, setAnnouncement] = useState('');
  const status = useRef<HTMLParagraphElement>(null);

  return (
    <>
      <p>
        Orders keep the customer&rsquo;s name, contact details, address and instructions, the
        courier of a delivery, and what staff wrote about refunds and discounts. You can have these
        emptied once an order is old enough. The emails about it go then too, and the
        customer&rsquo;s link to follow it stops working. The audit log keeps the reasons for
        discounts, and the internet address and browser each order was placed from. What was ordered
        and the amounts always stay, so your reports don&rsquo;t change.
      </p>
      {settings.readOnlyReason ? <Banner.Info>{settings.readOnlyReason}</Banner.Info> : null}
      <p ref={status} tabIndex={-1} role="status" className="outline-none empty:hidden">
        {announcement}
      </p>
      {/* Someone who only looks sees each change; someone editing keeps what they typed. */}
      <SettingsForm
        key={settings.canChange ? 'edit' : settings.etag}
        settings={settings}
        onSaving={() => setAnnouncement('')}
        onSaved={() => {
          // Nothing takes focus while it is empty, so it is filled first.
          flushSync(() => setAnnouncement('Saved.'));
          status.current?.focus();
        }}
        focusAfter={() => (announcement ? status.current : null)}
      />
    </>
  );
}

function SettingsForm({
  settings,
  onSaving,
  onSaved,
  focusAfter,
}: {
  settings: Settings;
  onSaving: () => void;
  onSaved: () => void;
  /** What gets focus once the question is answered, if not the button that asked it. */
  focusAfter: () => HTMLElement | null;
}) {
  const { canChange } = settings;
  const queryClient = useQueryClient();
  const query = customerDetailsSettingsQuery();
  const [etag, setEtag] = useState(settings.etag);
  const [asking, setAsking] = useState<{ keepDays: number; preview: Preview }>();
  const saveButton = useRef<HTMLButtonElement>(null);
  const changedMeanwhile = useRef<HTMLDivElement>(null);
  const form = useForm<Values, unknown, Output>({
    resolver: zodResolver(schema),
    defaultValues: valuesOf(settings),
  });
  const { save, stale, reload } = useSave(form, {
    formField: (field) => (field === 'keepDays' ? 'keepDays' : undefined),
    fallback: "Couldn't save the setting. Try again.",
    refreshes: query.queryKey,
  });
  const after = useWatch({ control: form.control, name: 'after' });
  const { errors, isSubmitting } = form.formState;

  function show(fresh: Settings) {
    setEtag(fresh.etag);
    form.reset(valuesOf(fresh), { keepFieldsRef: true });
  }

  const send = (keepDays: number | null) =>
    save(
      () =>
        backoffice.PUT('/api/backoffice/settings/customer-details', {
          params: { header: { 'If-Match': etag } },
          body: { keepDays },
        }),
      (saved) => {
        queryClient.setQueryData(query.queryKey, saved);
        show(saved);
        onSaved();
        return Promise.resolve();
      },
    );

  /** What so many days would empty, or nothing when that can't be told, which the form then says. */
  async function look(keepDays: number) {
    try {
      const { data, error, response } = await backoffice.GET(
        '/api/backoffice/settings/customer-details/preview',
        { params: { query: { keepDays } } },
      );
      if (data) {
        setAsking({ keepDays, preview: data });
      } else {
        form.setError('root', {
          message: problemMessage(response, error, "Couldn't count the orders. Try again."),
        });
      }
    } catch {
      form.setError('root', { message: unreachableMessage });
    }
  }

  const submit = form.handleSubmit(async (values) => {
    onSaving();
    await (values.after === 'days' ? look(values.keepDays) : send(null));
  });

  return (
    <>
      <form noValidate onSubmit={(event) => void submit(event)}>
        <fieldset disabled={!canChange} className="flex flex-col gap-6">
          <legend className="mb-3 font-medium">Customers&rsquo; details on finished orders</legend>
          {stale ? (
            <div ref={changedMeanwhile}>
              <StaleBanner
                thing="setting"
                onReload={() =>
                  void reload(
                    query,
                    (fresh) => {
                      show(fresh);
                      saveButton.current?.focus();
                      return true;
                    },
                    '',
                  )
                }
              />
            </div>
          ) : null}
          <FormProblem message={errors.root?.message} />
          <label className="flex items-center gap-3">
            <input type="radio" value="never" className="size-5" {...form.register('after')} />
            Keep them
          </label>
          <label className="flex items-center gap-3">
            <input type="radio" value="days" className="size-5" {...form.register('after')} />
            Empty them after a while
          </label>
          {after === 'days' ? (
            <Field.Root error={errors.keepDays?.message}>
              <Field.Label>Days to keep them</Field.Label>
              <Field.Control
                inputMode="numeric"
                autoComplete="off"
                {...form.register('keepDays')}
              />
              <Field.Hint>
                Counted from when the order was placed, from 30 to 3650. An order still being made
                keeps them until it is finished.
              </Field.Hint>
              <Field.Error />
            </Field.Root>
          ) : null}
          {canChange ? (
            <Button
              ref={saveButton}
              type="submit"
              className="self-start"
              disabled={isSubmitting || stale}
              focusableWhenDisabled
            >
              Save
            </Button>
          ) : null}
        </fieldset>
      </form>
      <Confirm
        asking={asking}
        onCancel={() => setAsking(undefined)}
        onConfirm={async (keepDays) => {
          await send(keepDays);
          setAsking(undefined);
        }}
        finalFocus={() =>
          focusAfter() ?? changedMeanwhile.current?.querySelector('button') ?? saveButton.current
        }
      />
    </>
  );
}

function Confirm({
  asking,
  onCancel,
  onConfirm,
  finalFocus,
}: {
  asking: { keepDays: number; preview: Preview } | undefined;
  onCancel: () => void;
  onConfirm: (keepDays: number) => Promise<void>;
  finalFocus: () => HTMLElement | null;
}) {
  const [busy, setBusy] = useState(false);

  return (
    <Dialog.Root
      open={asking !== undefined}
      disablePointerDismissal
      onOpenChange={(next) => {
        if (!next && !busy) {
          onCancel();
        }
      }}
    >
      <Dialog.Popup finalFocus={finalFocus}>
        {asking ? (
          <>
            <Dialog.Title>Empty details after {asking.keepDays} days?</Dialog.Title>
            <Dialog.Description>
              <Effect {...asking} />
            </Dialog.Description>
            <div className="flex justify-end gap-3">
              <Dialog.Close
                ref={focusOnMount}
                disabled={busy}
                render={<Button variant="ghost" focusableWhenDisabled />}
              >
                Cancel
              </Dialog.Close>
              <Button
                disabled={busy}
                focusableWhenDisabled
                onClick={() => {
                  setBusy(true);
                  void onConfirm(asking.keepDays).finally(() => setBusy(false));
                }}
              >
                {busy ? 'Saving…' : asking.preview.orders > 0 ? 'Empty them and save' : 'Save'}
              </Button>
            </div>
          </>
        ) : null}
      </Dialog.Popup>
    </Dialog.Root>
  );
}

function Effect({ keepDays, preview }: { keepDays: number; preview: Preview }) {
  const { orders, placedBefore, nextAt } = preview;
  const count = `${orders.toLocaleString()} ${orders === 1 ? 'order' : 'orders'}`;
  return (
    <>
      {orders > 0
        ? `Within the hour, ${count} placed before ${shortDate(placedBefore)} lose their customer’s name, contact details, address, instructions, refund notes and the reasons staff gave for discounts. `
        : 'No order is that old yet, so nothing goes now. '}
      {nextAt
        ? `From ${shortDate(nextAt)}, each newer order loses them ${keepDays} days after it was placed. `
        : `Each new order loses them ${keepDays} days after it was placed. `}
      The courier of a delivery, the emails about the order and the link to follow it go too.
      Customers whose orders are all emptied show as “Erased customer” in your list. This can’t be
      undone.
    </>
  );
}
