import { afterEach, describe, expect, it } from 'vite-plus/test';
import { i18n } from '@/i18n';
import { formatPrice, summary, timeAgo } from './format';

describe('format', () => {
  afterEach(() => i18n.changeLanguage('en'));

  it('formats prices in euro', () => {
    expect(formatPrice(1234.5)).toBe('€1,234.50');
    expect(formatPrice(120)).toBe('€120.00');
  });

  it('describes recent times', () => {
    expect(timeAgo(new Date().toISOString())).toBe('just now');
    expect(timeAgo(new Date(Date.now() - 3 * 3_600_000).toISOString())).toBe('3 hours ago');
  });

  // A phone whose clock runs a few minutes late would otherwise show a new message "in 4 minutes".
  it('never talks about the future', () => {
    expect(timeAgo(new Date(Date.now() + 4 * 60_000).toISOString())).toBe('just now');
  });

  it('follows the chosen language', async () => {
    await i18n.changeLanguage('bg');
    expect(formatPrice(1234.5).replace(/\s/g, ' ')).toBe('1234,50 €');
    expect(timeAgo(new Date().toISOString())).toBe('току-що');
    expect(timeAgo(new Date(Date.now() - 3 * 3_600_000).toISOString())).toBe('преди 3 часа');
  });
});

describe('summary', () => {
  it('keeps short texts on one line', () => {
    expect(summary('Red mug.\n\nNo chips.')).toBe('Red mug. No chips.');
  });

  it('cuts long texts at a word, within 160 characters', () => {
    const result = summary('word '.repeat(60));
    expect(result.length).toBeLessThanOrEqual(160);
    expect(result.endsWith('word…')).toBe(true);
  });

  it('cuts a text without spaces at the limit', () => {
    expect(summary('x'.repeat(300))).toHaveLength(160);
  });
});
