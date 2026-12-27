import { PageTitle } from '@demo/ui/page-title';
import { Link, useMatches } from '@tanstack/react-router';

/** The way back from this page: Home, then each named route it is inside. */
export function Breadcrumbs() {
  const matches = useMatches();
  const crumbs = [
    { name: 'Home', path: '/', search: {} },
    // A page keeps what it was asked for, such as a report's period.
    ...matches.flatMap(({ staticData, pathname, search }) =>
      staticData.crumb ? [{ name: staticData.crumb, path: pathname, search }] : [],
    ),
  ];

  return (
    <>
      <PageTitle>{`${crumbs.at(-1)!.name} · Back office`}</PageTitle>
      <nav aria-label="Breadcrumb">
        <ol className="text-muted-foreground flex flex-wrap gap-2 text-sm">
          {crumbs.map(({ name, path, search }, index) => (
            <li key={path} className="flex gap-2">
              {index > 0 ? <span aria-hidden="true">/</span> : null}
              {index === crumbs.length - 1 ? (
                <span aria-current="page">{name}</span>
              ) : (
                <Link to={path} search={search} className="underline">
                  {name}
                </Link>
              )}
            </li>
          ))}
        </ol>
      </nav>
    </>
  );
}
