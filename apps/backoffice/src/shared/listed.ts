const list = new Intl.ListFormat('en-US', { type: 'conjunction' });

/** Names in a sentence: "A", "A and B", "A, B, and C". */
export const listed = (names: string[]) => list.format(names);
