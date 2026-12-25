interface Line {
  id: string;
  parentLineId: string | null;
  name: string;
}

/** Which combo a line is a part of, for those who can't see that it is indented under it. */
export function PartOf({ line, lines }: { line: Line; lines: Line[] }) {
  const combo = lines.find(({ id }) => id === line.parentLineId);
  return combo ? <span className="sr-only">, part of {combo.name}</span> : null;
}
