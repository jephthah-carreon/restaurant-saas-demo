import { createFileRoute } from '@tanstack/react-router';

export const Route = createFileRoute('/')({ component: HelloPage });

function HelloPage() {
  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <div className="text-center">
        <h1 className="text-3xl font-semibold">Back office</h1>
        <p className="mt-2 text-gray-700">Hello from {window.location.host}</p>
      </div>
    </main>
  );
}
