import { Button } from '@demo/ui/button';
import { createFileRoute } from '@tanstack/react-router';
import { useState } from 'react';

export const Route = createFileRoute('/')({ component: HelloPage });

function HelloPage() {
  const [waves, setWaves] = useState(0);

  return (
    <main className="grid min-h-dvh place-items-center p-6 font-sans">
      <div className="text-center">
        <h1 className="text-3xl font-semibold">Landing</h1>
        <p className="text-muted-foreground mt-2">Hello from {window.location.host}</p>
        <Button className="mt-6" onClick={() => setWaves((count) => count + 1)}>
          Wave back
        </Button>
        <p role="status" className="text-muted-foreground mt-2 h-5 text-sm">
          {waves > 0 ? `Waved ${waves} ${waves === 1 ? 'time' : 'times'}` : null}
        </p>
      </div>
    </main>
  );
}
