import { describe, expect, it } from 'vite-plus/test';
import { sha256Hex as hash, solve } from './challenge';

describe('solve', () => {
  it('finds the number the server picked', async () => {
    const proof = await solve({
      salt: 'abc123',
      hash: await hash('abc1231234'),
      maxNumber: 5000,
      token: 't',
    });

    expect(proof).toEqual({ token: 't', number: 1234 });
  });

  it('finds the last possible number', async () => {
    const proof = await solve({ salt: 's', hash: await hash('s999'), maxNumber: 999, token: 't' });

    expect(proof.number).toBe(999);
  });

  it('fails clearly when there is no answer', async () => {
    await expect(
      solve({ salt: 's', hash: await hash('nope'), maxNumber: 100, token: 't' }),
    ).rejects.toThrow('security check');
  });
});
