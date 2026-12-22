import { parseMinorUnits } from '@demo/ui/money';
import { z } from 'zod';

const message = 'Enter a price from 0 to 10000, such as 12.50.';

/** A price typed in major units, as minor units. */
export const priceSchema = z
  .string()
  .transform(parseMinorUnits)
  .pipe(z.number(message).max(1_000_000, message));
