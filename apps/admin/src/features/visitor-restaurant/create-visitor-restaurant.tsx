import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { platformSessionKey } from '../../shared/session';
import { marketNames, type Market } from '../tenants/tenant-labels';
import { tenantsQuery } from '../tenants/tenants-query';
import { visitorRestaurantQuery, type VisitorRestaurantStatus } from './visitor-restaurant-query';

const maxNameLength = 40;

const schema = z.object({
  name: z
    .string()
    .trim()
    .min(1, 'Enter a name.')
    .max(maxNameLength, `Use up to ${maxNameLength} characters.`),
  market: z.enum(['us', 'au']),
});

type Values = z.infer<typeof schema>;

/** Makes the demo admin's restaurant, or finishes one whose set-up stopped halfway. */
export function CreateVisitorRestaurant({
  status,
  onSettled,
}: {
  status: VisitorRestaurantStatus;
  /** Called once this form has nothing left to do, with what to announce. */
  onSettled: (announcement: string) => void;
}) {
  const queryClient = useQueryClient();
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { name: status.restaurant?.name ?? '', market: 'us' },
  });
  const { errors, isSubmitting } = form.formState;
  const unfinished = status.restaurant;

  // Whatever went wrong, the restaurant may be there by now.
  const readAgain = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: visitorRestaurantQuery().queryKey }),
      queryClient.invalidateQueries({ queryKey: tenantsQuery().queryKey, exact: true }),
    ]);
    return queryClient.getQueryData(visitorRestaurantQuery().queryKey);
  };

  const submit = form.handleSubmit(async (body) => {
    const { data, response, error } = await platform.POST('/api/platform/visitor-restaurant', {
      body,
    });
    if (response.status === 401) {
      queryClient.setQueryData(platformSessionKey, null);
      return;
    }

    const byField = fieldErrors(error);
    if (byField.name) {
      form.setError('name', { message: byField.name }, { shouldFocus: true });
      return;
    }

    if (!data) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't make the restaurant. Try again."),
      });
    }

    const now = await readAgain();
    if (data) {
      onSettled(`${data.name} is ready.`);
    } else if (now && !now.canCreate) {
      onSettled('');
    }
  });

  return (
    <>
      <p>
        Make a restaurant that only you can open, with a store, a menu and taxes ready to order
        from. It lasts up to 24 hours, or until nobody has had it open for two. Each visitor gets
        one at a time.
      </p>
      {status.canCreate && errors.root?.message ? (
        <Banner.Danger>{errors.root.message}</Banner.Danger>
      ) : null}
      {!status.canCreate ? (
        <Banner.Info>
          {status.freePlaces === 0
            ? 'Every place is taken right now. One comes free when another visitor’s restaurant ends, so look again later.'
            : 'Your last restaurant is being cleared away. Refresh the page in a minute to make another.'}
        </Banner.Info>
      ) : (
        <form
          noValidate
          onSubmit={(event) =>
            void submit(event).catch(async () => {
              form.setError('root', { message: unreachableMessage });
              await readAgain();
            })
          }
          className="flex max-w-xl flex-col gap-4"
        >
          {unfinished ? (
            <p>The set-up of {unfinished.name} stopped halfway.</p>
          ) : (
            <>
              <Field.Root error={errors.name?.message}>
                <Field.Label>Name</Field.Label>
                <Field.Control autoComplete="off" {...form.register('name')} />
                <Field.Hint>
                  Up to {maxNameLength} characters, without links or contact details.
                </Field.Hint>
                <Field.Error />
              </Field.Root>
              <Field.Root>
                <Field.Label>Market</Field.Label>
                <Field.Select {...form.register('market')}>
                  {(Object.keys(marketNames) as Market[]).map((key) => (
                    <option key={key} value={key}>
                      {marketNames[key]}
                    </option>
                  ))}
                </Field.Select>
                <Field.Hint>Sets the currency, the taxes and the menu it starts with.</Field.Hint>
              </Field.Root>
              <p>
                {status.freePlaces} of the demo&rsquo;s 20 places{' '}
                {status.freePlaces === 1 ? 'is' : 'are'} free.
              </p>
            </>
          )}
          <Button
            type="submit"
            disabled={isSubmitting}
            focusableWhenDisabled
            className="self-start"
          >
            {isSubmitting ? 'Setting it up…' : unfinished ? 'Finish the set-up' : 'Make it'}
          </Button>
        </form>
      )}
    </>
  );
}
