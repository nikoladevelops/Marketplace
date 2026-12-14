import { describe, expect, it } from 'vite-plus/test';
import { sha256HexSync } from './sha256';

async function webCrypto(text: string) {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
  return Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join('');
}

describe('sha256HexSync', () => {
  it('matches the known test vectors', () => {
    expect(sha256HexSync('')).toBe(
      'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
    );
    expect(sha256HexSync('abc')).toBe(
      'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad',
    );
  });

  // Lengths around the 55/56/64 byte block edges, and non-ASCII text.
  it.each(
    [1, 55, 56, 63, 64, 65, 119, 120, 200].map((n) => 'x'.repeat(n)).concat(['ще', 'a1b2c3😀']),
  )('matches WebCrypto for %s', async (text) => {
    expect(sha256HexSync(text)).toBe(await webCrypto(text));
  });
});
