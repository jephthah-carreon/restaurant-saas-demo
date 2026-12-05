import { Button } from '../../../packages/ui/src/Button';

export function HomePage() {
  return (
    <main>
      <img src="/logo.svg" alt="Demo Burgers" />
      <Button onClick={() => undefined}>Order now</Button>
    </main>
  );
}
