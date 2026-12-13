import { afterEach, describe, expect, it } from 'vite-plus/test';
import { i18n } from '@/i18n';
import { formatPrice, timeAgo } from './format';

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

  it('follows the chosen language', async () => {
    await i18n.changeLanguage('bg');
    expect(formatPrice(1234.5).replace(/\s/g, ' ')).toBe('1234,50 €');
    expect(timeAgo(new Date().toISOString())).toBe('току-що');
    expect(timeAgo(new Date(Date.now() - 3 * 3_600_000).toISOString())).toBe('преди 3 часа');
  });
});
