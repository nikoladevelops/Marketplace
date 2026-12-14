// Runs before the page is drawn: a saved or system dark theme is applied at once, so the page
// never flashes white first. src/lib/theme.ts takes over after that (same storage key).
try {
  var saved = localStorage.getItem('marketplace.theme');
  if (
    saved === 'dark' ||
    (saved !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches)
  ) {
    document.documentElement.classList.add('dark');
  }
} catch {
  // Storage blocked (private mode in some browsers): the light theme it is.
}
