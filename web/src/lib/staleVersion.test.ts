import { afterEach, beforeEach, describe, expect, it, vi } from 'vite-plus/test';
import { reloadOnStaleVersion } from './staleVersion';

function setup(start: number) {
  const target = new EventTarget();
  const reload = vi.fn();
  let time = start;
  reloadOnStaleVersion(target as unknown as Window, reload, () => time);
  const fail = () => {
    const event = new Event('vite:preloadError', { cancelable: true });
    target.dispatchEvent(event);
    return event;
  };
  const leave = () => target.dispatchEvent(new Event('beforeunload'));
  return { reload, fail, leave, later: (ms: number) => (time += ms) };
}

describe('reloadOnStaleVersion', () => {
  beforeEach(() => {
    const saved = new Map<string, string>();
    vi.stubGlobal('localStorage', {
      getItem: (key: string) => saved.get(key) ?? null,
      setItem: (key: string, value: string) => saved.set(key, value),
    });
  });
  afterEach(() => vi.unstubAllGlobals());

  it('reloads once when the page code of an old version is gone', () => {
    const { reload, fail } = setup(1_000_000);

    const event = fail();

    expect(reload).toHaveBeenCalledTimes(1);
    expect(event.defaultPrevented).toBe(true);
  });

  it('does not reload in a loop when loading keeps failing', () => {
    const { reload, fail, later } = setup(2_000_000);
    fail();
    later(2_000);

    const second = fail();

    expect(reload).toHaveBeenCalledTimes(1);
    expect(second.defaultPrevented).toBe(false); // the error page shows instead
  });

  // Firefox cancels the page code still downloading when the visitor goes to another address. A reload
  // then would cancel their navigation and keep them here. The failure counts as handled, so the router
  // does not reload either.
  it('does not reload while the visitor is leaving the page', () => {
    const { reload, fail, leave } = setup(4_000_000);
    leave();

    const event = fail();

    expect(reload).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(true);
  });

  it('reloads again after a leave that was called off', () => {
    const { reload, fail, leave, later } = setup(5_000_000);
    leave();
    later(6_000);

    fail();

    expect(reload).toHaveBeenCalledTimes(1);
  });

  // Without storage the last reload cannot be remembered: an endless reload loop would be possible.
  it('never reloads by itself when the browser blocks storage', () => {
    vi.stubGlobal('localStorage', {
      getItem: () => {
        throw new DOMException('blocked', 'SecurityError');
      },
      setItem: () => {
        throw new DOMException('blocked', 'SecurityError');
      },
    });
    const { reload, fail } = setup(3_000_000);

    const event = fail();

    expect(reload).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(false);
  });
});
