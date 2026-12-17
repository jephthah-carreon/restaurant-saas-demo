import { Field } from '@demo/ui/field';
import { useId } from 'react';
import { useFormContext, useWatch } from 'react-hook-form';
import { z } from 'zod';
import { marketNames, type Market } from './tenant-labels';

/** The currencies a market's prices can be in; AU covers Australia and New Zealand. */
export const currencies: Record<Market, readonly string[]> = { us: ['USD'], au: ['AUD', 'NZD'] };

export const tenantFieldsSchema = z
  .object({
    name: z
      .string()
      .trim()
      .min(1, 'Enter the restaurant’s name.')
      .max(200, 'Use up to 200 characters.'),
    market: z.enum(['us', 'au']),
    currency: z.string(),
    timeZone: z.string().trim().min(1, 'Choose a time zone, such as America/New_York.'),
  })
  .refine((values) => currencies[values.market].includes(values.currency), {
    path: ['currency'],
    message: 'Choose a currency for this market.',
  });

export type TenantFieldValues = z.infer<typeof tenantFieldsSchema>;

const timeZones =
  typeof Intl.supportedValuesOf === 'function' ? Intl.supportedValuesOf('timeZone') : [];

/** Name, market, currency and time zone, inside a FormProvider whose values include them. */
export function TenantFields({ marketLocked = false }: { marketLocked?: boolean }) {
  const {
    register,
    control,
    setValue,
    formState: { errors },
  } = useFormContext<TenantFieldValues>();
  const market = useWatch({ control, name: 'market' });
  const zoneList = useId();
  return (
    <>
      <Field.Root error={errors.name?.message}>
        <Field.Label>Name</Field.Label>
        <Field.Control autoComplete="off" {...register('name')} />
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.market?.message}>
        <Field.Label>Market</Field.Label>
        <Field.Select
          disabled={marketLocked}
          {...register('market', {
            onChange: (event: { target: { value: Market } }) =>
              setValue('currency', currencies[event.target.value][0] ?? ''),
          })}
        >
          {(Object.keys(marketNames) as Market[]).map((key) => (
            <option key={key} value={key}>
              {marketNames[key]}
            </option>
          ))}
        </Field.Select>
        {marketLocked ? (
          <Field.Hint>A shared demo restaurant keeps its market and currency.</Field.Hint>
        ) : null}
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.currency?.message}>
        <Field.Label>Currency</Field.Label>
        <Field.Select disabled={marketLocked} {...register('currency')}>
          {currencies[market].map((code) => (
            <option key={code} value={code}>
              {code}
            </option>
          ))}
        </Field.Select>
        <Field.Error />
      </Field.Root>
      <Field.Root error={errors.timeZone?.message}>
        <Field.Label>Time zone</Field.Label>
        <Field.Control list={zoneList} autoComplete="off" {...register('timeZone')} />
        <Field.Hint>An IANA name, such as America/New_York or Australia/Sydney.</Field.Hint>
        <Field.Error />
      </Field.Root>
      <datalist id={zoneList}>
        {timeZones.map((zone) => (
          <option key={zone} value={zone} />
        ))}
      </datalist>
    </>
  );
}
