import { useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useRouterState } from '@tanstack/react-router';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { logout } from '@/api/generated/endpoints/auth/auth';
import { useGetUnreadCount } from '@/api/generated/endpoints/chat/chat';
import { currentUserQuery, useCurrentUser } from '@/lib/auth';
import { Avatar, Button } from './ui';

export function Header() {
  const { user, isAdmin } = useCurrentUser();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useRouterState({ select: (s) => s.location.search as { q?: string } });
  const [q, setQ] = useState(search.q ?? '');
  const unread = useGetUnreadCount({ query: { enabled: !!user, refetchInterval: 60_000 } });

  useEffect(() => setQ(search.q ?? ''), [search.q]);

  function onSearch(e: FormEvent) {
    e.preventDefault();
    void navigate({ to: '/', search: { q: q.trim() || undefined } });
  }

  async function onLogout() {
    await logout();
    queryClient.setQueryData(currentUserQuery.queryKey, null);
    queryClient.removeQueries({
      predicate: (query) => query.queryKey[0] !== currentUserQuery.queryKey[0],
    });
    void navigate({ to: '/' });
  }

  return (
    <header className="sticky top-0 z-20 border-b border-slate-200 bg-white/90 backdrop-blur">
      <div className="mx-auto flex max-w-7xl items-center gap-4 px-4 py-3">
        <Link to="/" className="flex shrink-0 items-center gap-2 font-bold text-brand-700">
          <img src="/brand.svg" alt="" className="size-8" />
          <span className="hidden sm:inline">Marketplace</span>
        </Link>

        <form onSubmit={onSearch} className="flex flex-1 items-center" role="search">
          <input
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder="Search for anything…"
            className="w-full rounded-full border border-slate-300 bg-slate-50 px-4 py-2 text-sm focus:border-brand-500 focus:bg-white focus:outline-none focus:ring-2 focus:ring-brand-200"
            aria-label="Search ads"
          />
        </form>

        <nav className="flex items-center gap-2">
          {user ? (
            <>
              <Link
                to="/messages"
                className="relative rounded-full p-2 text-xl hover:bg-slate-100"
                aria-label="Messages"
              >
                💬
                {!!unread.data?.count && (
                  <span className="absolute -top-0.5 -right-0.5 min-w-5 rounded-full bg-red-600 px-1.5 text-center text-xs font-semibold text-white">
                    {unread.data.count > 99 ? '99+' : unread.data.count}
                  </span>
                )}
              </Link>
              <Link to="/ads/new" className="hidden sm:block">
                <Button>+ Sell</Button>
              </Link>
              <UserMenu
                userName={user.userName}
                avatarUrl={user.avatarUrl}
                isAdmin={isAdmin}
                onLogout={onLogout}
              />
            </>
          ) : (
            <>
              <Link to="/login" search={{ redirect: undefined }}>
                <Button variant="ghost">Sign in</Button>
              </Link>
              <Link to="/register">
                <Button>Register</Button>
              </Link>
            </>
          )}
        </nav>
      </div>
    </header>
  );
}

function UserMenu({
  userName,
  avatarUrl,
  isAdmin,
  onLogout,
}: {
  userName: string;
  avatarUrl?: string | null;
  isAdmin: boolean;
  onLogout: () => void;
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const close = (e: MouseEvent) => !ref.current?.contains(e.target as Node) && setOpen(false);
    document.addEventListener('click', close);
    return () => document.removeEventListener('click', close);
  }, []);

  const item = 'block w-full px-4 py-2 text-left text-sm hover:bg-slate-50';

  return (
    <div ref={ref} className="relative">
      <button
        onClick={() => setOpen(!open)}
        className="flex items-center rounded-full ring-brand-200 hover:ring-4"
        aria-haspopup="menu"
        aria-expanded={open}
      >
        <Avatar url={avatarUrl} name={userName} size={36} />
      </button>
      {open && (
        <div
          role="menu"
          className="absolute right-0 mt-2 w-52 overflow-hidden rounded-xl bg-white py-1 shadow-lg ring-1 ring-slate-200"
          onClick={() => setOpen(false)}
        >
          <p className="border-b border-slate-100 px-4 py-2 text-xs text-muted">
            Signed in as <span className="font-medium text-ink">{userName}</span>
          </p>
          <Link to="/users/$userName" params={{ userName }} className={item}>
            My ads
          </Link>
          <Link to="/ads/new" className={item}>
            Sell something
          </Link>
          <Link to="/messages" className={item}>
            Messages
          </Link>
          <Link to="/settings" className={item}>
            Settings
          </Link>
          {isAdmin && (
            <Link to="/admin" search={{ tab: 'users' }} className={item}>
              Admin panel
            </Link>
          )}
          <button onClick={onLogout} className={`${item} border-t border-slate-100 text-red-600`}>
            Sign out
          </button>
        </div>
      )}
    </div>
  );
}
