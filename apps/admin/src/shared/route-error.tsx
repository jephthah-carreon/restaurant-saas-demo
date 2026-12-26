import { Button } from '@demo/ui/button';
import { useRouter } from '@tanstack/react-router';

/** What a page shows when its session check or its rendering failed. */
export function RouteError() {
  const router = useRouter();
  return (
    <div className="flex flex-col gap-4 p-6 font-sans md:p-10">
      <h1 className="text-2xl font-semibold">This page didn&apos;t load</h1>
      <p>Check your connection and try again.</p>
      <Button onClick={() => void router.invalidate()} className="self-start">
        Try again
      </Button>
    </div>
  );
}
