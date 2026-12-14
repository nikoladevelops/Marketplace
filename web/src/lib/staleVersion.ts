import { storage } from './storage';

// After a new version is deployed, a tab that is still open asks for the old version's page code
// (/assets/route-1a2b.js), which is gone. Vite reports that as "vite:preloadError". Reloading gets the new
// version; without it the visitor saw the error page. One reload at most every few seconds, so a truly
// broken network shows the error page instead of reloading for ever. Where the browser blocks storage the
// time of the last reload cannot be kept, so there is no automatic reload at all (the error page has a
// reload button).
const key = 'marketplace.staleReload';
const minGapMs = 10_000;

export function reloadOnStaleVersion(
  target: Pick<Window, 'addEventListener'> = window,
  reload = () => window.location.reload(),
  now = () => Date.now(),
) {
  target.addEventListener('vite:preloadError', (event) => {
    const last = Number(storage.get(key) ?? 0);
    if (now() - last < minGapMs) return;
    const stamp = String(now());
    storage.set(key, stamp);
    if (storage.get(key) !== stamp) return;
    event.preventDefault();
    reload();
  });
}
