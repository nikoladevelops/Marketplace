import { describe, expect, it } from 'vitest';
import { bg } from './bg';
import { en } from './en';

// Every text as [key, value], e.g. ['register.terms', 'I have read the <a>privacy notice</a>.'].
function texts(tree: object, prefix = ''): [string, string][] {
  return Object.entries(tree).flatMap(([key, value]) =>
    typeof value === 'string' ? [[prefix + key, value]] : texts(value, `${prefix}${key}.`),
  );
}

const tags = (text: string) => [...text.matchAll(/<\/?(\w+)>/g)].map((m) => m[0]).sort();
const values = (text: string) => [...text.matchAll(/{{\s*(\w+)\s*}}/g)].map((m) => m[1]).sort();
const bulgarian = new Map(texts(bg));

describe('translations', () => {
  it('Bulgarian has every English text', () => {
    expect(
      texts(en)
        .map(([key]) => key)
        .filter((key) => !bulgarian.has(key)),
    ).toEqual([]);
  });

  it.each(texts(en))('%s keeps the same {{values}} and <tags> in Bulgarian', (key, english) => {
    const translated = bulgarian.get(key) ?? '';
    expect(values(translated)).toEqual(values(english));
    expect(tags(translated)).toEqual(tags(english));
  });

  // <Trans> parses the text as HTML: a void tag such as <link> or <img> is closed at once, so
  // "<link>privacy notice</link>" rendered an empty link followed by plain text.
  it('uses no void HTML tags as placeholders', () => {
    const voidTags = /<(area|base|br|col|embed|hr|img|input|link|meta|source|track|wbr)>/;
    expect(
      texts(en)
        .concat(texts(bg))
        .filter(([, text]) => voidTags.test(text)),
    ).toEqual([]);
  });
});
