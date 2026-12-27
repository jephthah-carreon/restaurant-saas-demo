import { Link } from '@tanstack/react-router';

export function NotFoundPage() {
  return (
    <section className="flex flex-col gap-4">
      <title>Page not found · Admin</title>
      <h1 className="text-2xl font-semibold">Page not found</h1>
      <p>There's nothing at this address.</p>
      <Link to="/" className="self-start underline">
        Go to the tenant list
      </Link>
    </section>
  );
}
