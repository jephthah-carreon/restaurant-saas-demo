import { PageTitle } from '../page-title/page-title';
import type { ReactNode } from 'react';

/** A page with one card in the middle, for signing in and the steps around it. */
export function AuthPage({ title, children }: { title: string; children: ReactNode }) {
  return (
    <main className="bg-muted grid min-h-dvh place-items-center p-6 font-sans">
      <div className="bg-background border-border flex w-full max-w-sm flex-col gap-6 rounded-xl border p-8">
        <PageTitle>{title}</PageTitle>
        <h1 className="text-2xl font-semibold">{title}</h1>
        {children}
      </div>
    </main>
  );
}
