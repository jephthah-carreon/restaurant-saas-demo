import { Banner } from '@demo/ui/banner';
import { majorUnits } from '@demo/ui/money';
import { useQuery } from '@tanstack/react-query';
import { tenantPaymentsQuery, type TenantPayments } from './payments-query';
import type { Tenant } from './tenants-query';

type StoreSettings = TenantPayments['stores'][number];

function methodsOf(store: StoreSettings) {
  const methods = [
    store.webCard && 'storefront cards',
    store.webWallets && 'storefront wallets',
    store.posCash && 'POS cash',
    store.posCard && 'POS cards',
    store.kioskCard && 'kiosk cards',
  ].filter(Boolean);
  return methods.join(', ');
}

function surchargeText({
  name,
  percent,
  onSundays,
  dates,
}: NonNullable<StoreSettings['surcharge']>) {
  const days = [
    onSundays && 'Sundays',
    dates.length > 0 && `${dates.length} listed ${dates.length === 1 ? 'date' : 'dates'}`,
  ].filter(Boolean);
  return `${name}: ${percent}% on ${days.join(' and ')}.`;
}

/** The tenant's payment account, where its keys are kept, and each store's payment settings, to look at. */
export function TenantPayments({ tenant }: { tenant: Tenant }) {
  const payments = useQuery(tenantPaymentsQuery(tenant.id));

  return (
    <section aria-labelledby="tenant-payments" className="flex flex-col gap-4">
      <h2 id="tenant-payments" className="text-xl font-semibold">
        Payments
      </h2>
      {payments.data ? (
        <PaymentDetails payments={payments.data} />
      ) : payments.isError ? (
        <Banner.Danger>
          The payment settings didn&rsquo;t load. Refresh the page to try again.
        </Banner.Danger>
      ) : (
        <p role="status">Loading payment settings…</p>
      )}
    </section>
  );
}

function PaymentDetails({ payments }: { payments: TenantPayments }) {
  const { account } = payments;
  const money = (minor: number) => `${majorUnits(minor)} ${payments.currency}`;
  return (
    <>
      <Banner.Info>{payments.notice}</Banner.Info>
      <dl className="grid gap-x-6 gap-y-1 sm:grid-cols-[max-content_minmax(0,1fr)]">
        <dt className="text-muted-foreground">Account</dt>
        <dd className="break-words">
          {account.provider} {account.providerAccountId} ({account.mode}, {account.currency},{' '}
          {account.market.toUpperCase()})
        </dd>
        <dt className="text-muted-foreground">Restaurant currency</dt>
        <dd>{payments.currency}</dd>
        <dt className="text-muted-foreground">API version</dt>
        <dd className="break-words">{account.apiVersion}</dd>
        <dt className="text-muted-foreground">Secret key kept under</dt>
        <dd className="break-all">{account.secretKeyRef}</dd>
        <dt className="text-muted-foreground">Webhook secret kept under</dt>
        <dd className="break-all">{account.webhookSecretRef}</dd>
      </dl>
      {payments.stores.length === 0 ? (
        <p>No stores yet.</p>
      ) : (
        <ul aria-label="Store payment settings" className="flex flex-col gap-3">
          {payments.stores.map((store) => (
            <li key={store.storeId} className="rounded-md border p-3">
              <p className="font-medium">
                {store.storeName}
                {store.saved ? '' : ' (defaults)'}
              </p>
              <p>Takes {methodsOf(store) || 'no payments'}.</p>
              <p>
                {store.tipsEnabled
                  ? `Tips offered: ${store.tipPercentages.join('%, ')}%.`
                  : 'No tips offered.'}{' '}
                Delivery fee {money(store.deliveryFeeMinor)}.
              </p>
              {store.surcharge ? <p>{surchargeText(store.surcharge)}</p> : null}
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
