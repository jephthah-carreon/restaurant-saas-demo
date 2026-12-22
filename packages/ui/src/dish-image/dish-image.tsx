import { useState } from 'react';

/**
 * A dish's picture, or a placeholder when it has none or it doesn't load. It goes beside the dish's name, so screen
 * readers skip it. Set its width with `className`; the height follows.
 */
export function DishImage({
  url,
  className,
}: {
  url: string | null | undefined;
  className?: string;
}) {
  const [failedUrl, setFailedUrl] = useState<string>();
  return (
    <div
      className={[
        'bg-muted text-muted-foreground flex aspect-4/3 shrink-0 items-center justify-center overflow-hidden rounded-md',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {url && url !== failedUrl ? (
        <img
          src={url}
          alt=""
          loading="lazy"
          className="size-full object-cover"
          onError={() => setFailedUrl(url)}
        />
      ) : (
        <svg
          aria-hidden="true"
          viewBox="0 0 24 24"
          className="h-1/2"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.5"
          strokeLinecap="round"
          strokeLinejoin="round"
        >
          <path d="M6 3v6a2 2 0 0 0 4 0V3M8 3v18M17 21v-7h-2V7q0-4 2-4z" />
        </svg>
      )}
    </div>
  );
}
