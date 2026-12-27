import { PageTitle } from '@demo/ui/page-title';
import { fieldErrors, problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Field } from '@demo/ui/field';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate } from '@tanstack/react-router';
import { FormProvider, useForm } from 'react-hook-form';
import { z } from 'zod';
import { platform } from '../../shared/api';
import { platformSessionQuery } from '../../shared/session';
import { TenantFields, tenantFieldsSchema } from './tenant-fields';

const schema = tenantFieldsSchema.and(
  z.object({
    slug: z
      .string()
      .trim()
      .regex(
        /^[a-z0-9](?:[a-z0-9-]{1,61}[a-z0-9])$/,
        'Use 3 to 63 lower-case letters, digits and hyphens, starting and ending with a letter or digit.',
      ),
  }),
);

type Values = z.infer<typeof schema>;

const fields = ['slug', 'name', 'market', 'currency', 'timeZone'] as const;

export function CreateTenant() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const session = useQuery(platformSessionQuery());
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { slug: '', name: '', market: 'us', currency: 'USD', timeZone: '' },
  });
  const { errors, isSubmitting } = form.formState;

  const submit = form.handleSubmit(async (values) => {
    const { data, error, response } = await platform.POST('/api/platform/tenants', {
      body: values,
    });
    if (data) {
      await queryClient.invalidateQueries({ queryKey: ['platform', 'tenants'] });
      await navigate({ to: '/tenants/$tenantId', params: { tenantId: data.id } });
      return;
    }

    const byField = fieldErrors(error);
    for (const field of fields) {
      const message = byField[field];
      if (message) {
        form.setError(field, { message });
      }
    }

    if (response.status === 409) {
      form.setError('slug', {
        message: problemMessage(response, error, 'Another tenant has this slug.'),
      });
    } else if (Object.keys(byField).length === 0) {
      form.setError('root', {
        message: problemMessage(response, error, "Couldn't create the tenant. Try again."),
      });
    }
  });

  return (
    <div className="flex max-w-xl flex-col gap-6">
      <div>
        <PageTitle>New tenant · Admin</PageTitle>
        <h1 className="text-3xl font-semibold">New tenant</h1>
        <p className="text-muted-foreground mt-1">A restaurant business with its own host name.</p>
      </div>
      {session.data?.isDemo ? (
        <Banner.Info>Demo admins can look around but can&rsquo;t create tenants.</Banner.Info>
      ) : null}
      <form
        noValidate
        onSubmit={(event) =>
          void submit(event).catch(() => form.setError('root', { message: unreachableMessage }))
        }
        className="flex flex-col gap-4"
      >
        {errors.root?.message ? <Banner.Danger>{errors.root.message}</Banner.Danger> : null}
        <Field.Root error={errors.slug?.message}>
          <Field.Label>Slug</Field.Label>
          <Field.Control autoComplete="off" spellCheck={false} {...form.register('slug')} />
          <Field.Hint>
            The start of its host name, such as harbor-grill. It can’t change later.
          </Field.Hint>
          <Field.Error />
        </Field.Root>
        <FormProvider {...form}>
          <TenantFields />
        </FormProvider>
        <div className="flex gap-3">
          <Button type="submit" disabled={isSubmitting || session.data?.isDemo !== false}>
            {isSubmitting ? 'Creating…' : 'Create tenant'}
          </Button>
          <Link
            to="/"
            className="inline-flex h-10 items-center px-4 text-sm font-medium underline-offset-4 hover:underline"
          >
            Cancel
          </Link>
        </div>
      </form>
    </div>
  );
}
