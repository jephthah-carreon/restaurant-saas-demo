import { writeFile } from 'node:fs/promises';
import { documents, generateTypes } from './documents.mjs';

for (const document of documents) {
  await writeFile(document.output, await generateTypes(document.source));
  console.log(`generated src/generated/${document.name}.ts`);
}
