import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { DishImage } from '@demo/ui/dish-image';
import { formatMoney } from '@demo/ui/money';
import { useSuspenseQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import type { ReactNode } from 'react';
import { backoffice } from '../../shared/api';
import { ConfirmButton } from '../../shared/confirm-button';
import { listed } from '../../shared/listed';
import { AddCategory, RenameCategory } from './category-forms';
import { ItemForm } from './item-form';
import {
  isPart,
  mealsWith,
  menuQuery,
  tagNames,
  type MenuCategory,
  type MenuItem,
  type MenuItemKind,
} from './menu-query';
import { moved, MoveButtons } from './move-buttons';
import { PresetForm } from './preset-form';
import { useMenuChanges } from './use-menu-changes';

type Opened =
  | { kind: 'item'; item: MenuItem }
  | { kind: 'new'; itemKind: MenuItemKind }
  | { kind: 'preset' }
  | { kind: 'rename'; category: MenuCategory };

/** The menu every store shares: its categories in order, each with its items. */
export function MenuPage() {
  const { data: menu } = useSuspenseQuery(menuQuery());
  const { opened, open, announce, say, done, change, busy, feedback, dialog } =
    useMenuChanges<Opened>();

  const { canChange, textLocked, limits } = menu;
  const itemsById = new Map(menu.items.map((item) => [item.id, item]));
  const categoryIds = menu.categories.map(({ id }) => id);
  const loose = menu.items.filter((item) => item.categoryIds.length === 0);

  async function moveCategory(category: MenuCategory, index: number, step: 1 | -1) {
    const params = { header: { 'If-Match': menu.categoryOrderEtag } };
    const body = { categoryIds: moved(categoryIds, index, step) };
    const result = await change(
      () => backoffice.PUT('/api/backoffice/menu/category-order', { params, body }),
      "Couldn't move the category. Try again.",
    );
    if (result) {
      say(`${category.name} is now ${index + step + 1} of ${categoryIds.length}.`);
    }
  }

  async function moveItem(category: MenuCategory, item: MenuItem, index: number, step: 1 | -1) {
    const { id, name, itemIds, itemOrderEtag } = category;
    const params = { path: { categoryId: id }, header: { 'If-Match': itemOrderEtag } };
    const body = { itemIds: moved(itemIds, index, step) };
    const result = await change(
      () =>
        backoffice.PUT('/api/backoffice/menu/categories/{categoryId}/item-order', { params, body }),
      "Couldn't move the item. Try again.",
    );
    if (result) {
      say(`${item.name} is now ${index + step + 1} of ${itemIds.length} in ${name}.`);
    }
  }

  async function archiveCategory({ id, name, etag }: MenuCategory) {
    const params = { path: { categoryId: id }, header: { 'If-Match': etag } };
    const result = await change(
      () => backoffice.DELETE('/api/backoffice/menu/categories/{categoryId}', { params }),
      "Couldn't archive the category. Try again.",
    );
    if (result) {
      announce(`${name} archived.`);
    }
  }

  async function archiveItem({ id, name, etag }: MenuItem) {
    const params = { path: { menuItemId: id }, header: { 'If-Match': etag } };
    const result = await change(
      () => backoffice.DELETE('/api/backoffice/menu/items/{menuItemId}', { params }),
      "Couldn't archive the item. Try again.",
    );
    if (result) {
      announce(`${name} archived.`);
    }
  }

  function categoryActions(category: MenuCategory, index: number) {
    return (
      <>
        <MoveButtons
          name={category.name}
          index={index}
          count={categoryIds.length}
          disabled={busy}
          onMove={(step) => void moveCategory(category, index, step)}
        />
        {textLocked ? null : (
          <>
            <Button
              variant="secondary"
              aria-label={`Rename ${category.name}`}
              disabled={busy}
              onClick={() => open({ kind: 'rename', category })}
            >
              Rename
            </Button>
            <ConfirmButton
              title={`Archive ${category.name}?`}
              description="The category comes off the menu. Its items stay, in their other categories or in none."
              confirm="Archive category"
              aria-label={`Archive ${category.name}`}
              disabled={busy}
              onConfirm={() => void archiveCategory(category)}
            >
              Archive
            </ConfirmButton>
          </>
        )}
      </>
    );
  }

  function itemActions(item: MenuItem) {
    const meals = mealsWith(item, menu).map(({ name }) => name);
    const keepsCombos = textLocked && (item.kind === 'combo' || isPart(item, menu));
    return (
      <>
        <Button
          variant="secondary"
          aria-label={`Edit ${item.name}`}
          disabled={busy}
          onClick={() => open({ kind: 'item', item })}
        >
          Edit
        </Button>
        {keepsCombos ? null : (
          <ConfirmButton
            title={`Archive ${item.name}?`}
            description={[
              "It comes off the menu at every store. You can't bring it back, only add it again.",
              ...(meals.length > 0
                ? [
                    `It is no longer a choice in ${listed(meals)}. A combo can’t be ordered while a choice it needs has nothing left.`,
                  ]
                : []),
            ].join(' ')}
            confirm={item.kind === 'combo' ? 'Archive combo' : 'Archive item'}
            aria-label={`Archive ${item.name}`}
            disabled={busy}
            onConfirm={() => void archiveItem(item)}
          >
            Archive
          </ConfirmButton>
        )}
      </>
    );
  }

  return (
    <div className="flex max-w-3xl flex-col gap-6">
      <div className="flex flex-wrap items-baseline justify-between gap-3">
        <h1 className="text-2xl font-semibold">Menu</h1>
        <div className="flex flex-wrap gap-4">
          <Link to="/menu/store" className="underline">
            Store prices and stock
          </Link>
          <Link to="/menu/modifiers" className="underline">
            Modifier groups
          </Link>
        </div>
      </div>
      {menu.readOnlyReason ? <Banner.Info>{menu.readOnlyReason}</Banner.Info> : null}
      {canChange && textLocked ? (
        <Banner.Info>
          This is a shared demo restaurant. You can change prices, images, categories and the order,
          and add preset dishes; names and descriptions stay as they are.
        </Banner.Info>
      ) : null}
      {feedback}
      {!canChange ? null : menu.items.length >= limits.items ? (
        <p>The menu has room for {limits.items} items. Archive one to add another.</p>
      ) : (
        <div className="flex flex-wrap gap-3">
          {textLocked ? null : (
            <>
              <Button disabled={busy} onClick={() => open({ kind: 'new', itemKind: 'standard' })}>
                Add an item
              </Button>
              <Button
                variant="secondary"
                disabled={busy}
                onClick={() => open({ kind: 'new', itemKind: 'combo' })}
              >
                Add a combo
              </Button>
            </>
          )}
          <Button
            variant={textLocked ? 'primary' : 'secondary'}
            disabled={busy}
            onClick={() => open({ kind: 'preset' })}
          >
            Add a preset dish
          </Button>
        </div>
      )}
      {menu.categories.length === 0 && menu.items.length === 0 ? <p>The menu is empty.</p> : null}
      {menu.categories.map((category, index) => (
        <MenuSection
          key={category.id}
          id={category.id}
          name={category.name}
          actions={canChange ? categoryActions(category, index) : null}
        >
          {category.itemIds.map((id, itemIndex) => {
            const item = itemsById.get(id);
            return item ? (
              <ItemRow key={id} item={item}>
                {canChange ? (
                  <>
                    <MoveButtons
                      name={item.name}
                      place={category.name}
                      index={itemIndex}
                      count={category.itemIds.length}
                      disabled={busy}
                      onMove={(step) => void moveItem(category, item, itemIndex, step)}
                    />
                    {itemActions(item)}
                  </>
                ) : null}
              </ItemRow>
            ) : null;
          })}
        </MenuSection>
      ))}
      {loose.length > 0 ? (
        <MenuSection id="loose" name="Not in a category">
          {loose.map((item) => (
            <ItemRow key={item.id} item={item}>
              {canChange ? itemActions(item) : null}
            </ItemRow>
          ))}
        </MenuSection>
      ) : null}
      {!canChange || textLocked ? null : menu.categories.length >= limits.categories ? (
        <p>The menu has room for {limits.categories} categories. Archive one to add another.</p>
      ) : (
        <AddCategory onAdded={({ name }) => done(`${name} added.`)} />
      )}
      {dialog(
        opened?.kind === 'item' ? (
          <ItemForm
            item={opened.item}
            kind={opened.item.kind}
            menu={menu}
            onSaved={({ name }) => done(`${name} saved.`)}
          />
        ) : opened?.kind === 'new' ? (
          <ItemForm
            item={null}
            kind={opened.itemKind}
            menu={menu}
            onSaved={({ name }) => done(`${name} added.`)}
          />
        ) : opened?.kind === 'preset' ? (
          <PresetForm menu={menu} onSaved={({ name }) => done(`${name} added.`)} />
        ) : opened?.kind === 'rename' ? (
          <RenameCategory
            category={opened.category}
            onSaved={({ name }) => done(`${name} saved.`)}
          />
        ) : null,
      )}
    </div>
  );
}

function MenuSection({
  id,
  name,
  actions,
  children,
}: {
  id: string;
  name: string;
  actions?: ReactNode;
  children: ReactNode[];
}) {
  const headingId = `menu-${id}`;
  return (
    <section aria-labelledby={headingId} className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-2">
        <h2 id={headingId} className="flex-1 text-xl font-semibold">
          {name}
        </h2>
        {actions}
      </div>
      {children.length > 0 ? (
        <ul className="border-border divide-border flex flex-col divide-y rounded-md border">
          {children}
        </ul>
      ) : (
        <p className="text-muted-foreground">No items yet.</p>
      )}
    </section>
  );
}

function ItemRow({ item, children }: { item: MenuItem; children: ReactNode }) {
  return (
    <li className="flex flex-wrap items-center gap-3 p-3">
      <DishImage url={item.image?.small.url} className="w-16" />
      <div className="min-w-48 flex-1">
        <div className="flex flex-wrap justify-between gap-x-3">
          <h3 className="font-medium">{item.name}</h3>
          <p className="tabular-nums">{formatMoney(item.basePrice)}</p>
        </div>
        {item.kind === 'combo' ? <p className="text-sm">Combo</p> : null}
        {item.description ? (
          <p className="text-muted-foreground text-sm">{item.description}</p>
        ) : null}
        {item.dietaryTags.length > 0 ? (
          <p className="text-muted-foreground text-sm">
            {item.dietaryTags.map((tag) => tagNames[tag]).join(', ')}
          </p>
        ) : null}
      </div>
      <div className="flex flex-wrap gap-2">{children}</div>
    </li>
  );
}
