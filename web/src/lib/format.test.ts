import { describe, expect, it } from 'vite-plus/test';
import { formatPrice, timeAgo } from './format';

describe('format', () => {
  it('formats prices in euro', () => {
    expect(formatPrice(1234.5)).toBe('€1,234.50');
    expect(formatPrice(120)).toBe('€120.00');
  });

  it('describes recent times', () => {
    expect(timeAgo(new Date().toISOString())).toBe('just now');
    expect(timeAgo(new Date(Date.now() - 3 * 3_600_000).toISOString())).toBe('3 hours ago');
  });
});
