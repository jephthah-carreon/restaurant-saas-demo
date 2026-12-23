import { z } from 'zod';

const max = 500;
const sharedMax = 40;

/** A support session's reason. Other visitors read the ones given in a shared demo restaurant, so those are short. */
function schemaOf(length: number) {
  return z.object({
    reason: z
      .string()
      .trim()
      .min(1, 'Enter a reason.')
      .max(length, `Keep the reason to ${length} characters.`),
  });
}

const schema = schemaOf(max);
const sharedSchema = schemaOf(sharedMax);

export function reasonSchema(isTenantSeeded: boolean) {
  return isTenantSeeded ? sharedSchema : schema;
}
