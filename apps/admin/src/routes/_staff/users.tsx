import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { FindUser } from '../../features/users/find-user';

interface UsersSearch {
  email?: string;
}

export const Route = createFileRoute('/_staff/users')({
  validateSearch: (search: Record<string, unknown>): UsersSearch =>
    typeof search.email === 'string' && search.email.trim() !== ''
      ? { email: search.email.trim() }
      : {},
  component: UsersPage,
});

function UsersPage() {
  const { email } = Route.useSearch();
  const navigate = useNavigate();
  return (
    <FindUser
      key={email ?? ''}
      email={email}
      onSearch={(next) => void navigate({ to: '/users', search: { email: next.trim() } })}
    />
  );
}
