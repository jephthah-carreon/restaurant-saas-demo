import type { ReactNode } from 'react';

const tones = {
  info: 'border-border bg-muted text-foreground',
  warning: 'border-amber-300 bg-amber-50 text-amber-950',
  danger: 'border-red-300 bg-red-50 text-red-950',
} as const;

function Banner({ tone, children }: { tone: keyof typeof tones; children: ReactNode }) {
  return (
    <div
      role={tone === 'danger' ? 'alert' : 'status'}
      data-tone={tone}
      className={`flex flex-wrap items-center gap-3 rounded-lg border px-4 py-3 text-sm ${tones[tone]}`}
    >
      {children}
    </div>
  );
}

/** A message across the page. `Danger` is announced at once; the others wait for a pause. */
const BannerTones = {
  Info: ({ children }: { children: ReactNode }) => <Banner tone="info">{children}</Banner>,
  Warning: ({ children }: { children: ReactNode }) => <Banner tone="warning">{children}</Banner>,
  Danger: ({ children }: { children: ReactNode }) => <Banner tone="danger">{children}</Banner>,
};

export { BannerTones as Banner };
