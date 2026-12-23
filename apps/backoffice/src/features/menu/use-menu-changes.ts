import { useChanges } from '../../shared/use-changes';
import { menuQuery } from './menu-query';

/** `useChanges` for the menu's pages. */
export const useMenuChanges = <TOpened>() => useChanges<TOpened>(menuQuery().queryKey);
