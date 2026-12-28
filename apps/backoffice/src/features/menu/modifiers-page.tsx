import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { formatMoney } from '@demo/ui/money';
import { useSuspenseQuery } from '@tanstack/react-query';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { listed } from '../../shared/listed';
import { isMadeOfItems, menuQuery, type ModifierGroup } from './menu-query';
import { ModifierGroupForm } from './modifier-group-form';
import { useMenuChanges } from './use-menu-changes';

/** The choices customers make on items, such as a side or extras. */
export function ModifiersPage() {
  const { data: menu } = useSuspenseQuery(menuQuery());
  const { opened, open, announce, done, change, busy, feedback, dialog } = useMenuChanges<{
    group: ModifierGroup | null;
  }>();
  const { canChange, textLocked, limits, modifierGroups: groups } = menu;

  async function archive({ id, name, etag }: ModifierGroup) {
    const params = { path: { modifierGroupId: id }, header: { 'If-Match': etag } };
    const result = await change(
      () => backoffice.DELETE('/api/backoffice/menu/modifier-groups/{modifierGroupId}', { params }),
      "Couldn't archive the group. Try again.",
    );
    if (result) {
      announce(`${name} archived.`);
    }
  }

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Modifier groups</h1>
      <p>
        The choices customers make on an item, such as a side or extras. Items can share a group.
        Edit an item to choose its groups.
      </p>
      {menu.readOnlyReason ? <Banner.Info>{menu.readOnlyReason}</Banner.Info> : null}
      {canChange && textLocked ? (
        <Banner.Info>
          This is a shared demo restaurant. You can change prices, limits and the order; names and
          options stay as they are.
        </Banner.Info>
      ) : null}
      {feedback}
      {!canChange || textLocked ? null : groups.length >= limits.modifierGroups ? (
        <p>
          The menu has room for {limits.modifierGroups} modifier groups. Archive one to add another.
        </p>
      ) : (
        <div>
          <Button disabled={busy} onClick={() => open({ group: null })}>
            Add a modifier group
          </Button>
        </div>
      )}
      {groups.length === 0 ? (
        <p>There are no modifier groups yet.</p>
      ) : (
        <ul className="border-border divide-border flex flex-col divide-y rounded-md border">
          {groups.map((group) => {
            const items = menu.items.filter((item) =>
              item.modifierGroups.some((link) => link.modifierGroupId === group.id),
            );
            const uses = items.length;
            const meals = items.filter(({ kind }) => kind === 'combo').map(({ name }) => name);
            return (
              <li key={group.id} className="flex flex-wrap items-center gap-3 p-3">
                <GroupSummary group={group} uses={uses} />
                {canChange ? (
                  <div className="flex flex-wrap gap-2">
                    <Button
                      variant="secondary"
                      aria-label={`Edit ${group.name}`}
                      disabled={busy}
                      onClick={() => open({ group })}
                    >
                      Edit
                    </Button>
                    {textLocked ? null : (
                      <ConfirmButton
                        title={`Archive ${group.name}?`}
                        description={[
                          ...(uses > 0 ? [`It comes off ${itemCount(uses)}.`] : []),
                          ...(meals.length > 0
                            ? [
                                `${listed(meals)} will be sold without this choice, at the same price.`,
                              ]
                            : []),
                          "You can't bring it back, only add it again.",
                        ].join(' ')}
                        confirm="Archive group"
                        aria-label={`Archive ${group.name}`}
                        disabled={busy}
                        onConfirm={() => void archive(group)}
                      >
                        Archive
                      </ConfirmButton>
                    )}
                  </div>
                ) : null}
              </li>
            );
          })}
        </ul>
      )}
      {dialog(
        opened ? (
          <ModifierGroupForm
            group={opened.group}
            menu={menu}
            onSaved={({ name }) => done(`${name} ${opened.group ? 'saved' : 'added'}.`)}
          />
        ) : null,
      )}
    </div>
  );
}

function GroupSummary({ group, uses }: { group: ModifierGroup; uses: number }) {
  const free = group.freeSelections > 0 ? `, first ${group.freeSelections} free` : '';
  return (
    <div className="min-w-48 flex-1">
      <h2 className="font-medium">{group.name}</h2>
      <p className="text-sm">
        {rule(group)}
        {free}
      </p>
      <p className="text-muted-foreground text-sm">
        {group.options
          .map(({ name, priceDelta }) =>
            priceDelta.amount > 0 ? `${name} (+${formatMoney(priceDelta)})` : name,
          )
          .join(', ')}
      </p>
      {isMadeOfItems(group) ? <p className="text-sm">Made of menu items, for combos</p> : null}
      {group.kitchenName ? (
        <p className="text-muted-foreground text-sm">The kitchen sees {group.kitchenName}</p>
      ) : null}
      <p className="text-muted-foreground text-sm">
        {uses > 0 ? `On ${itemCount(uses)}` : 'Not on any item'}
      </p>
    </div>
  );
}

const itemCount = (count: number) => `${count} ${count === 1 ? 'item' : 'items'}`;

function rule({ minSelections: min, maxSelections: max }: ModifierGroup) {
  if (max === null) {
    return min === 0 ? 'Choose any number' : `Choose at least ${min}`;
  }

  if (min === max) {
    return `Choose ${min}`;
  }

  return min === 0 ? `Choose up to ${max}` : `Choose ${min} to ${max}`;
}
