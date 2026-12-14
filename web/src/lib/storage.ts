// localStorage that never throws. Browsers that block site data (a "block all cookies" setting, some
// private modes, sandboxed frames) throw on every access, and at start-up that left a blank page.
// Without storage the choices (theme, language) simply last until the tab is closed.
export const storage = {
  get(key: string): string | null {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  },
  set(key: string, value: string) {
    try {
      localStorage.setItem(key, value);
    } catch {
      // Not saved; the choice still applies to this page.
    }
  },
};
