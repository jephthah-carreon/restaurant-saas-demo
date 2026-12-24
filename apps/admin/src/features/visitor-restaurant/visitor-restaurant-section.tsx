import { problemMessage, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { platform } from '../../shared/api';
import { platformSessionKey } from '../../shared/session';
import { CreateVisitorRestaurant } from './create-visitor-restaurant';
import { visitorRestaurantQuery, type VisitorRestaurant } from './visitor-restaurant-query';

const time = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });

/** A demo admin's own restaurant: making it, and the way in. */
export function VisitorRestaurantSection() {
  const { data, isError } = useQuery(visitorRestaurantQuery());
  const heading = useRef<HTMLHeadingElement>(null);
  const [announcement, setAnnouncement] = useState('');

  // The form it was sent from has left, and the focus with it.
  const settled = (text: string) => {
    setAnnouncement(text);
    heading.current?.focus();
  };

  return (
    <section
      aria-labelledby="your-restaurant"
      className="border-border flex flex-col gap-4 rounded-md border p-4"
    >
      <h2
        ref={heading}
        id="your-restaurant"
        tabIndex={-1}
        className="text-xl font-semibold outline-none"
      >
        A restaurant of your own
      </h2>
      <p role="status">{announcement}</p>
      {data?.restaurant?.isReady ? (
        <OwnRestaurant restaurant={data.restaurant} />
      ) : data ? (
        <CreateVisitorRestaurant
          key={data.restaurant?.tenantId ?? 'new'}
          status={data}
          onSettled={settled}
        />
      ) : isError ? (
        <Banner.Danger>This part didn&rsquo;t load. Refresh the page to try again.</Banner.Danger>
      ) : (
        <p>Loading…</p>
      )}
    </section>
  );
}

const places = {
  storefront: { label: 'Open the storefront', suffix: '' },
  manage: { label: 'Open the back office', suffix: '&to=manage' },
} as const;

type Place = keyof typeof places;

function OwnRestaurant({ restaurant }: { restaurant: VisitorRestaurant }) {
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string>();
  const [blocked, setBlocked] = useState<{ place: Place; url: string }>();

  const enter = async (place: Place) => {
    // Opened in the click itself: a tab opened after the request may be blocked as a popup.
    const tab = window.open('', '_blank');
    setBusy(true);
    setMessage(undefined);
    setBlocked(undefined);
    try {
      const { data, response, error } = await platform.POST(
        '/api/platform/visitor-restaurant/link',
      );
      if (!data) {
        tab?.close();
        if (response.status === 401) {
          queryClient.setQueryData(platformSessionKey, null);
        } else {
          setMessage(problemMessage(response, error, "Couldn't open it. Try again."));
          await queryClient.invalidateQueries({ queryKey: visitorRestaurantQuery().queryKey });
        }
      } else if (tab) {
        tab.opener = null;
        tab.location.href = data.url + places[place].suffix;
      } else {
        setBlocked({ place, url: data.url + places[place].suffix });
      }
    } catch {
      tab?.close();
      setMessage(unreachableMessage);
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <p>
        <strong>{restaurant.name}</strong> is at {restaurant.host} until{' '}
        {time.format(new Date(restaurant.endsAt))} at the latest, or until nobody has had it open
        for two hours. Only this browser can open it, so go in from here.
      </p>
      {message ? <Banner.Danger>{message}</Banner.Danger> : null}
      {restaurant.status === 'active' ? (
        <div className="flex flex-wrap gap-3">
          {(Object.keys(places) as Place[]).map((place) => (
            <Button
              key={place}
              variant="secondary"
              disabled={busy}
              focusableWhenDisabled
              onClick={() => void enter(place)}
            >
              {places[place].label}
            </Button>
          ))}
        </div>
      ) : (
        <p>The platform&rsquo;s staff suspended it, so it can&rsquo;t be opened.</p>
      )}
      {blocked ? (
        <p role="status">
          Your browser blocked the new tab.{' '}
          <a href={blocked.url} target="_blank" rel="noopener noreferrer" className="underline">
            {places[blocked.place].label}
          </a>{' '}
          within a minute.
        </p>
      ) : null}
    </>
  );
}
