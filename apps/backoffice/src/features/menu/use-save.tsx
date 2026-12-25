import type { FieldPath, FieldValues, UseFormReturn } from 'react-hook-form';
import { useSave } from '../../shared/use-save';
import { menuQuery } from './menu-query';

// A form only sends the groups and meals it read, so a refused one has changed or gone since.
const isStale = (fields: string[]) =>
  fields.some((field) => field.endsWith('.modifierGroupId') || field === 'mealUpgradeComboId');

/** `useSave` for the menu's forms. */
export function useMenuSave<TValues extends FieldValues, TOutput>(
  form: UseFormReturn<TValues, unknown, TOutput>,
  formField: (field: string) => FieldPath<TValues> | undefined,
  fallback: string,
) {
  return useSave(form, { formField, fallback, refreshes: menuQuery().queryKey, isStale });
}
