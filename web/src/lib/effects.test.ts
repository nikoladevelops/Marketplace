import { describe, expect, it } from 'vitest';

// React calls whatever an effect returns as its clean-up function. A one-line effect such as
//   useLayoutEffect(() => element.scrollIntoView(), [])
// returns that call's result: newer browsers return a Promise from scrollIntoView, and the chat page
// crashed with "destroy is not a function". Effects must use a block body: () => { ... }.
// Every source file's text, read by Vite at test time.
const sources = import.meta.glob<string>(
  ['../**/*.{ts,tsx}', '!../**/*.test.*', '!../api/generated/**'],
  {
    query: '?raw',
    import: 'default',
    eager: true,
  },
);

describe('effects', () => {
  it('use a block body, so they never return a value by accident', () => {
    const oneLiners = Object.entries(sources).flatMap(([file, text]) =>
      text
        .split('\n')
        .filter((line) => /use(Layout)?Effect\(\s*(async\s*)?\(\)\s*=>\s*[^{\s]/.test(line))
        .map((line) => `${file}: ${line.trim()}`),
    );
    expect(oneLiners).toEqual([]);
  });
});
