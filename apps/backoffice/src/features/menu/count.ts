import { z } from 'zod';

const message = 'Enter a whole number.';

/** A number of choices typed in a form. */
export const countSchema = z
  .string()
  .trim()
  .regex(/^\d{1,3}$/, message)
  .transform(Number);

/** The same, where empty means no number. */
export const optionalCountSchema = z
  .string()
  .trim()
  .regex(/^\d{0,3}$/, message)
  .transform((text) => (text === '' ? null : Number(text)));

/** A number of choices as the text of its field. */
export const countText = (count: number | null | undefined) => count?.toString() ?? '';
