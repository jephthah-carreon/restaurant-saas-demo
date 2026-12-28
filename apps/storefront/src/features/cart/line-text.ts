import { formatMoney } from '@demo/ui/money';
import type { CartLine } from './cart-store';
import type { QuoteLine } from './quote-query';

/** The choices, and under them each part of a combo with its own. */
export const detailsOf = ({ options, parts }: QuoteLine) =>
  [options, ...parts.map((part) => [part, ...part.options])]
    .map((names) => names.map(({ name }) => name).join(', '))
    .filter((text) => text !== '');

const fixChoices = 'Change your choices or remove it to order the rest.';

/** What the customer should know about a line: why it can't be ordered, or that its price changed. */
export function notesOf({ price }: CartLine, { problem, options, parts, unitPrice }: QuoteLine) {
  switch (problem) {
    case 'soldOut':
      return ['Sold out. Remove it to order the rest.'];
    case 'notOnMenu':
      return ['No longer on the menu. Remove it to order the rest.'];
    case 'choiceSoldOut':
      return [
        ...new Set(
          [...options, ...parts.flatMap((part) => [part, ...part.options])]
            .filter(({ isSoldOut }) => isSoldOut)
            .map(({ name }) => `${name} is sold out. ${fixChoices}`),
        ),
      ];
    case 'choiceNotOffered':
      return [`A choice is no longer offered. ${fixChoices}`];
    case 'wrongChoices':
      return [
        `${parts.find((part) => part.problem !== null)?.name ?? 'This dish'} needs other choices. Change them or remove it to order the rest.`,
      ];
    case null:
      return price.amount === unitPrice.amount
        ? []
        : [`The price was ${formatMoney(price)} and is now ${formatMoney(unitPrice)}.`];
  }
}
