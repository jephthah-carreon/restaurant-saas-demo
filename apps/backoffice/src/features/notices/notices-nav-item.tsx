import { useQuery } from '@tanstack/react-query';
import { Link } from '@tanstack/react-router';
import { noticesQuery } from './notices-query';

/** "Notices" in the nav, with how many are new. */
export function NoticesNavItem() {
  const { data } = useQuery(noticesQuery());
  const unread = data?.filter((notice) => !notice.read).length ?? 0;

  return (
    <li>
      <Link
        to="/notices"
        className="block rounded-md px-3 py-2 hover:bg-zinc-800 aria-[current=page]:bg-zinc-800 aria-[current=page]:font-medium"
      >
        {unread > 0 ? `Notices (${unread} new)` : 'Notices'}
      </Link>
    </li>
  );
}
