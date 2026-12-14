import { useSyncExternalStore } from 'react';
import { storage } from './storage';

// Light or dark. Until the visitor picks one, the system setting decides (and is followed live).
// The choice is saved in this browser. public/theme.js applies it before the first paint, so a
// dark page never flashes white; this module keeps it in sync afterwards.
export type Theme = 'light' | 'dark';

const storageKey = 'marketplace.theme';
const systemDark = window.matchMedia('(prefers-color-scheme: dark)');
const listeners = new Set<() => void>();

function savedTheme(): Theme | null {
  const saved = storage.get(storageKey);
  return saved === 'light' || saved === 'dark' ? saved : null;
}

export const currentTheme = (): Theme => savedTheme() ?? (systemDark.matches ? 'dark' : 'light');

function apply() {
  document.documentElement.classList.toggle('dark', currentTheme() === 'dark');
  listeners.forEach((notify) => notify());
}

export function setTheme(theme: Theme) {
  storage.set(storageKey, theme);
  apply();
}

systemDark.addEventListener('change', apply);
// A choice made in another tab applies here too.
window.addEventListener('storage', (e) => {
  if (e.key === storageKey) apply();
});

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export const useTheme = () => useSyncExternalStore(subscribe, currentTheme);
