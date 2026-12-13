import { describe, expect, it } from 'vite-plus/test';
import { safeRedirect } from './guards';

// After login we jump to ?redirect=..., which anyone can put in a link.
// Only same-site paths may pass, or a phishing link could bounce users to another domain.
describe('safeRedirect', () => {
  it.each(['/ads/5', '/messages/3/bob?x=1', '/'])('keeps the local path %s', (path) => {
    expect(safeRedirect(path)).toBe(path);
  });

  it.each([
    '//evil.example',
    'https://evil.example',
    'javascript:alert(1)',
    'ads/5',
    '',
    undefined,
  ])('falls back to / for %s', (target) => {
    expect(safeRedirect(target)).toBe('/');
  });
});
