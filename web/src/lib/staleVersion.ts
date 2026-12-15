import { storage } from './storage';

// After a new version is deployed, a tab that is still open asks for the old version's page code
// (/assets/route-1a2b.js), which is gone. Vite reports that as "vite:preloadError". Reloading gets the new
// version; without it the visitor saw the error page. One reload at most every few seconds, so a truly
// broken network shows the error page instead of reloading for ever. Where the browser blocks storage the
// time of the last reload cannot be kept, so there is no automatic reload at all (the error page has a
// reload button).
//
// Leaving the page (a typed address, the back button to another site) cancels page code that is still
// downloading, and Firefox reports that as a failed load too. Reloading then cancelled the navigation the
// visitor had just started and kept them on this page. So a failure soon after "beforeunload" is marked as
// handled without a reload: unhandled, the router would reload the page by itself. (If the leave is called
// off, say in the "unsaved changes" prompt, automatic reloads work again shortly.)
const key = 'marketplace.staleReload';
const minGapMs = 10_000;
const leavingMs = 5_000;

export function reloadOnStaleVersion(
  target: Pick<Window, 'addEventListener'> = window,
  reload = () => window.location.reload(),
  now = () => Date.now(),
) {
  let leftAt = Number.NEGATIVE_INFINITY;
  target.addEventListener('beforeunload', () => {
    leftAt = now();
  });
  target.addEventListener('vite:preloadError', (event) => {
    if (now() - leftAt < leavingMs) {
      event.preventDefault();
      return;
    }
    const last = Number(storage.get(key) ?? 0);
    if (now() - last < minGapMs) return;
    const stamp = String(now());
    storage.set(key, stamp);
    if (storage.get(key) !== stamp) return;
    event.preventDefault();
    reload();
  });
}
