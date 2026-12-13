import { create } from 'zustand';
import { persist } from 'zustand/middleware';

// Client-only state: the ads this browser looked at, newest first. Saved in localStorage.
// Server data (ads, users, messages) lives in TanStack Query instead; this store is for
// things only the browser knows.
type RecentlyViewedState = {
  ids: number[];
  add: (id: number) => void;
  keepOnly: (existing: number[]) => void;
  clear: () => void;
};

const MAX = 30;

export const useRecentlyViewed = create<RecentlyViewedState>()(
  persist(
    (set) => ({
      ids: [],
      add: (id) => set((s) => ({ ids: [id, ...s.ids.filter((x) => x !== id)].slice(0, MAX) })),
      keepOnly: (existing) => set((s) => ({ ids: s.ids.filter((id) => existing.includes(id)) })),
      clear: () => set({ ids: [] }),
    }),
    { name: 'marketplace.recentlyViewed' },
  ),
);
