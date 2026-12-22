import { majorUnits } from '@demo/ui/money';
import type { FieldPath } from 'react-hook-form';
import { z } from 'zod';
import { countText, optionalCountSchema } from './count';
import { tagNames, type DietaryTag, type Menu, type MenuItem } from './menu-query';
import { priceSchema } from './price';

export const tags = Object.keys(tagNames) as DietaryTag[];

export const itemSchema = z.object({
  name: z.string().trim().min(1, 'Enter a name.').max(100, 'Use up to 100 characters.'),
  description: z.string().trim().max(500, 'Use up to 500 characters.'),
  price: priceSchema,
  taxCategoryId: z.string(),
  dietaryTags: z.array(z.enum(tags)),
  categoryIds: z.array(z.string()),
  modifierGroups: z.array(
    z.object({
      modifierGroupId: z.string(),
      minSelections: optionalCountSchema,
      maxSelections: optionalCountSchema,
    }),
  ),
});

export type ItemValues = z.input<typeof itemSchema>;
export type ItemOutput = z.output<typeof itemSchema>;

export function itemValues(item: MenuItem | null, menu: Menu): ItemValues {
  return {
    name: item?.name ?? '',
    description: item?.description ?? '',
    price: item ? majorUnits(item.basePrice.amount) : '',
    taxCategoryId: item?.taxCategoryId ?? menu.taxCategories[0]?.id ?? '',
    dietaryTags: item?.dietaryTags ?? [],
    categoryIds: item?.categoryIds ?? [],
    modifierGroups:
      item?.modifierGroups.map(({ modifierGroupId, minSelections, maxSelections }) => ({
        modifierGroupId,
        minSelections: countText(minSelections),
        maxSelections: countText(maxSelections),
      })) ?? [],
  };
}

/** The form's field for one the API names. */
export function itemField(field: string): FieldPath<ItemValues> | undefined {
  const limit = /^modifierGroups\[(\d+)\]\.(minSelections|maxSelections)$/.exec(field);
  if (limit) {
    return `modifierGroups.${Number(limit[1])}.${limit[2] as 'minSelections' | 'maxSelections'}`;
  }

  switch (field) {
    case 'basePrice':
      return 'price';
    case 'name':
    case 'description':
    case 'taxCategoryId':
      return field;
    default:
      return undefined;
  }
}
