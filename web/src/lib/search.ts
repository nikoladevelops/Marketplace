import { AdSort, type SearchAdsParams } from '@/api/generated/model';

// The home page's filters, read from the URL (?q=phone&categoryId=4&page=2).
// URLs are typed, edited and shared by people, so anything the API would refuse is dropped here
// instead of turning the whole page into an error: "page=1.5", "minPrice=1e400", "sort=cheap".
export type HomeSearch = Omit<SearchAdsParams, 'pageSize'>;

// Text filters. The router reads ?q=3500 as a number (and ?q=true as a boolean), but it is still text.
export function text(v: unknown) {
  const s = (typeof v === 'number' && Number.isFinite(v)) || typeof v === 'boolean' ? String(v) : v;
  return typeof s === 'string' && s.trim() ? s.trim() : undefined;
}

// "12,50" and "1 200" are how prices are written in Bulgarian: spaces go, one comma is a decimal point.
const toNumber = (v: unknown) => {
  if (typeof v === 'number') return v;
  if (typeof v !== 'string') return NaN;
  const plain = v.replace(/[\s\u00a0]/g, '');
  return (plain.match(/,/g) ?? []).length > 1 ? NaN : Number(plain.replace(',', '.'));
};

// 1, 2, 3 ... (pages, category ids)
export function positiveInt(v: unknown) {
  const n = toNumber(v);
  return Number.isSafeInteger(n) && n > 0 ? n : undefined;
}

// Far above any real price. Bigger numbers are written like "1e+21" in a URL, which the API refuses,
// and that turned the whole ad list into an error.
const maxAmount = 1e12;

// A price: zero or more, at most 2 decimals are kept.
export function amount(v: unknown) {
  if (v === '' || v === null) return undefined;
  const n = toNumber(v);
  return Number.isFinite(n) && n >= 0 && n <= maxAmount ? Math.round(n * 100) / 100 : undefined;
}

export function parseHomeSearch(s: Record<string, unknown>): HomeSearch {
  const q = text(s.q);
  const sort = Object.values(AdSort).includes(s.sort as AdSort) ? (s.sort as AdSort) : undefined;
  return {
    q,
    categoryId: positiveInt(s.categoryId),
    location: text(s.location),
    minPrice: amount(s.minPrice),
    maxPrice: amount(s.maxPrice),
    // "Relevance" needs search words; without them the list box had no such option and showed the wrong one.
    sort: sort === AdSort.Relevance && !q ? undefined : sort,
    page: positiveInt(s.page),
  };
}
