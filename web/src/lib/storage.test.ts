import { afterEach, describe, expect, it, vi } from 'vite-plus/test';
import { storage } from './storage';

// Browsers that block site data throw on every localStorage access; the app must still start.
describe('storage', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('reads nothing and saves nothing when the browser blocks storage', () => {
    const blocked = () => {
      throw new DOMException('The operation is insecure.', 'SecurityError');
    };
    vi.stubGlobal('localStorage', { getItem: blocked, setItem: blocked });

    expect(storage.get('marketplace.theme')).toBeNull();
    expect(() => storage.set('marketplace.theme', 'dark')).not.toThrow();
  });

  it('reads what was saved', () => {
    const saved = new Map<string, string>();
    vi.stubGlobal('localStorage', {
      getItem: (key: string) => saved.get(key) ?? null,
      setItem: (key: string, value: string) => saved.set(key, value),
    });

    storage.set('marketplace.language', 'bg');
    expect(storage.get('marketplace.language')).toBe('bg');
  });
});
