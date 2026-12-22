import { parseMinorUnits } from '@demo/ui/money';
import { z } from 'zod';

const message = 'Enter a price from 0 to 10000, such as 12.50.';

/** A price typed in major units, as minor units. */
export const priceSchema = z
  .string()
  .transform(parseMinorUnits)
  .pipe(z.number(message).max(1_000_000, message));

/** A price that may be left empty, which is null. */
export const optionalPriceSchema = z.string().transform((text, context) => {
  if (text.trim() === '') {
    return null;
  }

  const price = priceSchema.safeParse(text);
  if (!price.success) {
    context.addIssue({ code: 'custom', message });
    return z.NEVER;
  }

  return price.data;
});
