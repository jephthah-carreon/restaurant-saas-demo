import { Banner } from '@demo/ui/banner';
import { useSession } from '../../shared/session-provider';

/** In a demo session, says which persona the visitor is and links to the restaurant's other ones. */
export function PersonaBanner() {
  const { me } = useSession();
  if (!me.demo) {
    return null;
  }

  const { persona, personas } = me.demo;
  return (
    <Banner.Info>
      <span>
        You are signed in as {me.role.name} at {me.restaurant}.
      </span>
      {personas
        .filter(({ key }) => key !== persona)
        .map(({ key, role }) => (
          <a key={key} href={personaStart(key)} className="underline">
            Switch to {role}
          </a>
        ))}
    </Banner.Info>
  );
}

/** The storefront app serves the demo handoff, so this leaves the back office and comes back signed in. */
function personaStart(persona: string) {
  return `/demo/start?${new URLSearchParams({ persona, next: import.meta.env.BASE_URL }).toString()}`;
}
