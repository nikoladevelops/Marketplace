import { getChallenge } from '@/api/generated/endpoints/auth/auth';
import type { ChallengeResponse, ProofOfWork } from '@/api/generated/model';
import { i18n } from '@/i18n';
import { sha256HexSync } from './sha256';

// The API asks for a small proof of work before registering, and before logging in after a few
// wrong passwords (see Challenges.cs). The browser finds the number n for which
// SHA-256(salt + n) equals the given hash: about a second of work, without any third-party captcha.

const encoder = new TextEncoder();
const BATCH = 500; // hashes computed in parallel

export async function sha256Hex(text: string): Promise<string> {
  // crypto.subtle only exists on HTTPS and localhost; a phone opening http://192.168.x.x gets the fallback.
  if (!globalThis.crypto?.subtle) return sha256HexSync(text);
  const digest = await crypto.subtle.digest('SHA-256', encoder.encode(text));
  return Array.from(new Uint8Array(digest), (b) => b.toString(16).padStart(2, '0')).join('');
}

export async function solve(challenge: ChallengeResponse): Promise<ProofOfWork> {
  for (let start = 0; start <= challenge.maxNumber; start += BATCH) {
    const numbers = Array.from(
      { length: Math.min(BATCH, challenge.maxNumber - start + 1) },
      (_, i) => start + i,
    );
    const hashes = await Promise.all(numbers.map((n) => sha256Hex(challenge.salt + n)));
    const found = hashes.indexOf(challenge.hash);

    if (found >= 0) return { token: challenge.token, number: start + found };
  }

  throw new Error(i18n.t('common.securityCheckFailed'));
}

export async function solveChallenge(): Promise<ProofOfWork> {
  return solve(await getChallenge());
}
