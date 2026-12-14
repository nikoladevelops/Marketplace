import { describe, expect, it } from 'vite-plus/test';
import { amount, parseHomeSearch } from './search';

describe('parseHomeSearch', () => {
  it('keeps valid filters', () => {
    expect(
      parseHomeSearch({
        q: ' lamp ',
        categoryId: '4',
        minPrice: '9.99',
        maxPrice: 100,
        sort: 'Cheapest',
        page: '2',
      }),
    ).toEqual({
      q: 'lamp',
      categoryId: 4,
      location: undefined,
      minPrice: 9.99,
      maxPrice: 100,
      sort: 'Cheapest',
      page: 2,
    });
  });

  it.each([
    ['page', '1.5'],
    ['page', '0'],
    ['page', '-3'],
    ['page', '1e3x'],
    ['page', '99999999999999999999'],
    ['categoryId', '2.5'],
    ['minPrice', '1e400'],
    ['minPrice', '-5'],
    ['maxPrice', 'Infinity'],
    ['maxPrice', ''],
    ['sort', 'cheap'],
    ['q', '   '],
  ])('drops %s=%s', (key, value) => {
    expect(
      parseHomeSearch({ [key]: value })[key as keyof ReturnType<typeof parseHomeSearch>],
    ).toBeUndefined();
  });

  it('keeps at most 2 decimals of a price', () => {
    expect(parseHomeSearch({ minPrice: '10.555' }).minPrice).toBe(10.56);
  });
  // The router reads ?q=3500 as the number 3500: a model number is still a search.
  it('keeps numeric search text', () => {
    expect(parseHomeSearch({ q: 3500 }).q).toBe('3500');
    expect(parseHomeSearch({ location: 1000 }).location).toBe('1000');
  });
  // Bulgarian prices are written "12,50" and "1 200"; number fields and Number() refuse both.
  it('reads prices written the Bulgarian way', () => {
    expect(amount('12,50')).toBe(12.5);
    expect(amount('1 200')).toBe(1200);
    expect(amount('1\u00a0200,5')).toBe(1200.5);
    expect(amount('12,5,0')).toBeUndefined();
  });
  // 1e21 and up are written "1e+21" in the URL, which the API refuses: the whole list turned into an error.
  it('drops prices no ad can have', () => {
    expect(amount(1e21)).toBeUndefined();
    expect(parseHomeSearch({ maxPrice: '1e30' }).maxPrice).toBeUndefined();
    expect(amount('1000000')).toBe(1_000_000);
  });

  // The list box only offers "Relevance" while there are search words.
  it('drops sorting by relevance without search words', () => {
    expect(parseHomeSearch({ sort: 'Relevance' }).sort).toBeUndefined();
    expect(parseHomeSearch({ sort: 'Relevance', q: 'phone' }).sort).toBe('Relevance');
  });
});
