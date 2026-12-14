import { currentLanguage, i18n } from '@/i18n';

// Prices, dates and "3 hours ago" in the current language: "€1,234.50" / "1234,50 €".
const locales = { en: 'en-IE', bg: 'bg-BG' } as const;
const locale = () => locales[currentLanguage()] ?? locales.en;

export const formatPrice = (value: number) =>
  new Intl.NumberFormat(locale(), {
    style: 'currency',
    currency: 'EUR',
    maximumFractionDigits: 2,
  }).format(value);

const units: [Intl.RelativeTimeFormatUnit, number][] = [
  ['year', 31_536_000],
  ['month', 2_592_000],
  ['week', 604_800],
  ['day', 86_400],
  ['hour', 3_600],
  ['minute', 60],
];

// "3 hours ago", "yesterday", "2 months ago". Times from the server are never in the future; if they
// look like it, this device's clock is behind, and "just now" is the truth.
export function timeAgo(iso: string): string {
  const seconds = Math.min(0, (new Date(iso).getTime() - Date.now()) / 1000);
  const relative = new Intl.RelativeTimeFormat(locale(), { numeric: 'auto' });
  for (const [unit, size] of units) {
    if (Math.abs(seconds) >= size) return relative.format(Math.round(seconds / size), unit);
  }
  return i18n.t('time.justNow');
}

export const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: 'numeric' });

export const formatTime = (iso: string) =>
  new Date(iso).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' });

// One line of at most 160 characters, cut at a word: the length search results show.
export function summary(text: string, max = 160) {
  const line = text.replace(/\s+/g, ' ').trim();
  if (line.length <= max) return line;
  const cut = line.slice(0, max - 1);
  return `${cut.slice(0, cut.lastIndexOf(' ') > 80 ? cut.lastIndexOf(' ') : cut.length)}…`;
}
