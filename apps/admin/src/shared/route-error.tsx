import { PageTitle } from '@demo/ui/page-title';
import { Button } from '@demo/ui/button';
import { useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { platformSessionKey } from './session';

/** What a page shows when its session check or its rendering failed. */
export function RouteError() {
  const router = useRouter();
  const queryClient = useQueryClient();
  const retry = () => {
    const shown = queryClient
      .getQueryCache()
      .find({ queryKey: platformSessionKey, type: 'active' });
    // The page failed on what it had read, so all of it is dropped and read again. A session the layout shows stays
    // until its new answer is in, or the whole layout would go blank.
    void queryClient.resetQueries({
      predicate: (query) => query !== shown,
    });
    void queryClient.invalidateQueries({ queryKey: platformSessionKey });
    void router.invalidate();
  };
  return (
    <div className="flex flex-col gap-4 p-6 font-sans md:p-10">
      <PageTitle>This page didn&apos;t load · Admin</PageTitle>
      <h1 className="text-2xl font-semibold">This page didn&apos;t load</h1>
      <p>Check your connection and try again.</p>
      <Button onClick={retry} className="self-start">
        Try again
      </Button>
    </div>
  );
}
