import type { ReactNode } from 'react';

/** The frame around sign-in and MFA setup: a centred card with the page's heading. */
export function AuthPage({ title, children }: { title: string; children: ReactNode }) {
  return (
    <main className="bg-muted grid min-h-dvh place-items-center p-6 font-sans">
      <div className="bg-background border-border flex w-full max-w-sm flex-col gap-6 rounded-xl border p-8">
        <h1 className="text-2xl font-semibold">{title}</h1>
        {children}
      </div>
    </main>
  );
}
