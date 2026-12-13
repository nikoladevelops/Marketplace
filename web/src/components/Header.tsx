import { useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useRouterState } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { logout } from '@/api/generated/endpoints/auth/auth';
import { useGetUnreadCount } from '@/api/generated/endpoints/chat/chat';
import { currentLanguage, languages, setLanguage } from '@/i18n';
import { currentUserQuery, useCurrentUser } from '@/lib/auth';
import { Avatar, Button, Dropdown, cn, menuItemClass } from './ui';

export function Header() {
  const { t } = useTranslation();
  const { user, isAdmin } = useCurrentUser();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const unread = useGetUnreadCount({ query: { enabled: !!user, refetchInterval: 60_000 } });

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
      <div className="mx-auto flex max-w-7xl items-center gap-2 px-4 py-3 sm:gap-4">
        <Link to="/" className="flex shrink-0 items-center gap-2 font-bold text-brand-700">
          <img src="/brand.svg" alt="" className="size-8" />
          <span className="hidden sm:inline">Marketplace</span>
        </Link>

        {/* On phones the search gets its own row below. */}
        <SearchBox className="hidden flex-1 md:flex" />

        <nav className="ml-auto flex items-center gap-1 sm:gap-2">
          <LanguageSwitch />
          {user ? (
            <>
              <Link
                to="/messages"
                className="relative rounded-full p-2 text-xl hover:bg-slate-100"
                aria-label={t('header.messages')}
              >
                💬
                {!!unread.data?.count && (
                  <span className="absolute -top-0.5 -right-0.5 min-w-5 rounded-full bg-red-600 px-1.5 text-center text-xs font-semibold text-white">
                    {unread.data.count > 99 ? '99+' : unread.data.count}
                  </span>
                )}
              </Link>
              <Link to="/ads/new" aria-label={t('header.sell')}>
                <Button className="px-3 sm:px-4">
                  <span aria-hidden>+</span>
                  <span className="hidden sm:inline">{t('header.sell')}</span>
                </Button>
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
                <Button variant="ghost" className="px-3">
                  {t('header.signIn')}
                </Button>
              </Link>
              <Link to="/register">
                <Button className="px-3 sm:px-4">{t('header.register')}</Button>
              </Link>
            </>
          )}
        </nav>
      </div>
      <SearchBox className="flex px-4 pb-3 md:hidden" />
    </header>
  );
}

function SearchBox({ className }: { className: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const search = useRouterState({ select: (s) => s.location.search as { q?: string } });
  const [q, setQ] = useState(search.q ?? '');

  useEffect(() => {
    setQ(search.q ?? '');
  }, [search.q]);

  function onSearch(e: FormEvent) {
    e.preventDefault();
    void navigate({ to: '/', search: { q: q.trim() || undefined } });
  }

  return (
    <form onSubmit={onSearch} className={cn('items-center', className)} role="search">
      <input
        type="search"
        enterKeyHint="search"
        value={q}
        onChange={(e) => setQ(e.target.value)}
        placeholder={t('header.searchPlaceholder')}
        className="w-full rounded-full border border-slate-300 bg-slate-50 px-4 py-2 text-base focus:border-brand-500 focus:bg-white focus:ring-2 focus:ring-brand-200 focus:outline-none sm:text-sm"
        aria-label={t('header.searchLabel')}
      />
    </form>
  );
}

// "EN | BG": two short buttons, the active one highlighted.
function LanguageSwitch() {
  const { t } = useTranslation();
  const active = currentLanguage();

  return (
    <div
      role="group"
      aria-label={t('language.label')}
      className="flex rounded-full bg-slate-100 p-0.5 text-xs font-semibold"
    >
      {languages.map((language) => (
        <button
          key={language}
          onClick={() => void setLanguage(language)}
          aria-pressed={active === language}
          title={t(`language.${language}`)}
          lang={language}
          className={cn(
            'rounded-full px-2 py-1 uppercase',
            active === language ? 'bg-white text-ink shadow-sm' : 'text-muted hover:text-ink',
          )}
        >
          {language}
        </button>
      ))}
    </div>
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
  const { t } = useTranslation();
  return (
    <Dropdown
      label={t('header.accountMenu')}
      trigger={<Avatar url={avatarUrl} name={userName} size={36} />}
      triggerClassName="flex items-center rounded-full ring-brand-200 hover:ring-4"
    >
      <p className="border-b border-slate-100 px-4 py-2 text-xs text-muted">
        <Trans
          i18nKey="header.signedInAs"
          values={{ name: userName }}
          components={{ b: <span className="font-medium text-ink" /> }}
        />
      </p>
      <Link to="/users/$userName" params={{ userName }} className={menuItemClass}>
        {t('header.myAds')}
      </Link>
      <Link to="/ads/new" className={menuItemClass}>
        {t('header.sellSomething')}
      </Link>
      <Link to="/messages" className={menuItemClass}>
        {t('header.messages')}
      </Link>
      <Link to="/settings" className={menuItemClass}>
        {t('header.settings')}
      </Link>
      {isAdmin && (
        <Link to="/admin" search={{ tab: 'users' }} className={menuItemClass}>
          {t('header.adminPanel')}
        </Link>
      )}
      <button
        onClick={onLogout}
        className={cn(menuItemClass, 'border-t border-slate-100 text-red-600')}
      >
        {t('header.signOut')}
      </button>
    </Dropdown>
  );
}
