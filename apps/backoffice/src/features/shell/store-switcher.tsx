import { useSession } from '../../shared/session-provider';

/** Picks the store the screens show, among the user's own; someone with one store just sees its name. */
export function StoreSwitcher() {
  const { me, storeId, chooseStore } = useSession();
  const [first, ...others] = me.stores.open;
  if (!first) {
    return <p className="px-2 text-sm">No stores yet</p>;
  }

  if (others.length === 0) {
    return <p className="px-2 text-sm">{first.name}</p>;
  }

  return (
    <label className="flex flex-col gap-1 px-2 text-sm">
      Store
      <select
        value={storeId ?? ''}
        onChange={(event) => chooseStore(event.target.value || null)}
        className="h-10 rounded-md border border-zinc-600 bg-zinc-900 px-2"
      >
        <option value="">{me.stores.allStores ? 'All stores' : 'All your stores'}</option>
        {me.stores.open.map((store) => (
          <option key={store.id} value={store.id}>
            {store.name}
          </option>
        ))}
      </select>
    </label>
  );
}
