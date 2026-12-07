import { documents, isCurrent } from './documents.mjs';

const stale = [];
for (const document of documents) {
  if (!(await isCurrent(document))) stale.push(document.name);
}

if (stale.length > 0) {
  console.error(
    `The generated API client is stale for: ${stale.join(', ')}. Run \`pnpm api-client:generate\` and commit the result.`,
  );
  process.exit(1);
}
console.log('The generated API client matches the OpenAPI documents.');
