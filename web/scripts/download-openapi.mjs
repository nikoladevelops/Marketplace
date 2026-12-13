// Saves the running API's OpenAPI document to openapi.json (committed, so the build does not need the API).
const url = process.env.API_URL ?? 'http://localhost:5080';
const response = await fetch(`${url}/openapi/v1.json`);

if (!response.ok) {
  console.error(
    `Could not download ${url}/openapi/v1.json (${response.status}). Is the API running?`,
  );
  process.exit(1);
}

const { writeFile } = await import('node:fs/promises');
await writeFile('openapi.json', JSON.stringify(await response.json(), null, 2) + '\n');
console.log('openapi.json updated');
