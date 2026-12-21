import { Link, useMatches } from '@tanstack/react-router';

/** The way back from this page: Home, then each named route it is inside. */
export function Breadcrumbs() {
  const matches = useMatches();
  const crumbs = [
    { name: 'Home', path: '/' },
    ...matches.flatMap(({ staticData, pathname }) =>
      staticData.crumb ? [{ name: staticData.crumb, path: pathname }] : [],
    ),
  ];

  return (
    <nav aria-label="Breadcrumb">
      <ol className="text-muted-foreground flex flex-wrap gap-2 text-sm">
        {crumbs.map(({ name, path }, index) => (
          <li key={path} className="flex gap-2">
            {index > 0 ? <span aria-hidden="true">/</span> : null}
            {index === crumbs.length - 1 ? (
              <span aria-current="page">{name}</span>
            ) : (
              <Link to={path} className="underline">
                {name}
              </Link>
            )}
          </li>
        ))}
      </ol>
    </nav>
  );
}
