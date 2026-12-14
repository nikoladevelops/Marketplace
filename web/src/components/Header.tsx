import { Link, useNavigate, useRouterState } from '@tanstack/react-router';
import { useEffect, useState, type FormEvent } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { logout } from '@/api/generated/endpoints/auth/auth';
import { useGetUnreadCount } from '@/api/generated/endpoints/chat/chat';
import { currentLanguage, languages, setLanguage } from '@/i18n';
import { useCurrentUser, useForgetUser } from '@/lib/auth';
import { setTheme, useTheme } from '@/lib/theme';
import { Avatar, Dropdown, cn, menuItemClass, buttonClass } from './ui';
import { limits } from '@/lib/limits';
import { text } from '@/lib/search';

export function Header() {
  const { t } = useTranslation();
  const { user, isAdmin } = useCurrentUser();
  const navigate = useNavigate();
  const forgetUser = useForgetUser();
  const unread = useGetUnreadCount({ query: { enabled: !!user, refetchInterval: 60_000 } });
  // After signing in, come back to the page that was open (an ad, a search), not the homepage.
  const here = useRouterState({ select: (s) => s.location.href });
  const comeBackTo = /^\/(login|register|suspended)\b/.test(here) ? undefined : here;

  async function onLogout() {
    // Signed out here even if the request fails (offline): the screen must not keep showing the account.
    await logout().catch(() => undefined);
    forgetUser();
    void navigate({ to: '/' });
  }

  return (
    <header className="sticky top-0 z-20 border-b border-line bg-card/90 backdrop-blur">
      <div className="mx-auto flex max-w-7xl items-center gap-2 px-4 py-3 sm:gap-4">
        <Link to="/" className="flex shrink-0 items-center gap-2 font-bold text-accent">
          <img src="/brand.svg" alt="" className="size-8" />
          <span className="hidden sm:inline">Marketplace</span>
        </Link>

        {/* On phones the search gets its own row below. */}
        <SearchBox className="hidden flex-1 md:flex" />

        <nav className="ml-auto flex items-center gap-1 sm:gap-2">
          <ThemeSwitch />
          <LanguageSwitch />
          {user ? (
            <>
              <Link
                to="/messages"
                className="relative rounded-full p-2 text-xl hover:bg-fill"
                aria-label={t('header.messages')}
              >
                💬
                {!!unread.data?.count && (
                  <span className="absolute -top-0.5 -right-0.5 min-w-5 rounded-full bg-red-600 px-1.5 text-center text-xs font-semibold text-white">
                    {unread.data.count > 99 ? '99+' : unread.data.count}
                  </span>
                )}
              </Link>
              <Link
                to="/ads/new"
                aria-label={t('header.sell')}
                className={buttonClass({ className: 'px-3 sm:px-4' })}
              >
                <span aria-hidden>+</span>
                <span className="hidden sm:inline">{t('header.sell')}</span>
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
              <Link
                to="/login"
                search={{ redirect: comeBackTo }}
                className={buttonClass({ variant: 'ghost', className: 'px-2.5 sm:px-3' })}
              >
                {t('header.signIn')}
              </Link>
              {/* Below 360 px there is no room for both; the sign-in page links to registration. */}
              <Link
                to="/register"
                className={buttonClass({ className: 'px-3 max-[359px]:hidden sm:px-4' })}
              >
                {t('header.register')}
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
  // Read like the home page reads it: ?q=3500 arrives as a number.
  const current = useRouterState({ select: (s) => text((s.location.search as { q?: unknown }).q) });
  const [q, setQ] = useState(current ?? '');

  useEffect(() => {
    setQ(current ?? '');
  }, [current]);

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
        maxLength={limits.search}
        onChange={(e) => setQ(e.target.value)}
        placeholder={t('header.searchPlaceholder')}
        className="w-full rounded-full border border-line-strong bg-subtle px-4 py-2 text-base focus:border-brand-500 focus:bg-card focus:ring-2 focus:ring-brand-200 focus:outline-none sm:text-sm"
        aria-label={t('header.searchLabel')}
      />
    </form>
  );
}

// One button: the moon switches to the dark theme, the sun back to the light one.
function ThemeSwitch() {
  const { t } = useTranslation();
  const theme = useTheme();
  const next = theme === 'dark' ? 'light' : 'dark';

  return (
    <button
      onClick={() => setTheme(next)}
      aria-label={t(`theme.${next}`)}
      title={t(`theme.${next}`)}
      className="rounded-full p-2 text-lg leading-none hover:bg-fill"
    >
      <span aria-hidden>{theme === 'dark' ? '☀️' : '🌙'}</span>
    </button>
  );
}

// "EN | BG": two short buttons, the active one highlighted. On phones, where the header has little room
// (a 320 px screen in Bulgarian overflowed), one button that switches to the other language.
function LanguageSwitch() {
  const { t } = useTranslation();
  const active = currentLanguage();
  const other = languages.find((l) => l !== active) ?? languages[0];

  return (
    <>
      <button
        onClick={() => void setLanguage(other)}
        aria-label={t(`language.${other}`)}
        title={t(`language.${other}`)}
        lang={other}
        className="size-9 rounded-full bg-fill text-xs font-semibold uppercase sm:hidden"
      >
        {other}
      </button>
      <div
        role="group"
        aria-label={t('language.label')}
        className="hidden rounded-full bg-fill p-0.5 text-xs font-semibold sm:flex"
      >
        {languages.map((language) => (
          <button
            key={language}
            onClick={() => void setLanguage(language)}
            aria-pressed={active === language}
            // "EN" / "BG" on screen; screen readers would spell those out letter by letter.
            aria-label={t(`language.${language}`)}
            title={t(`language.${language}`)}
            lang={language}
            className={cn(
              'min-h-8 rounded-full px-2.5 uppercase',
              active === language ? 'bg-card text-ink shadow-sm' : 'text-muted hover:text-ink',
            )}
          >
            {language}
          </button>
        ))}
      </div>
    </>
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
      <p className="border-b border-line-soft px-4 py-2 text-xs text-muted">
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
      <Link to="/saved" className={menuItemClass}>
        {t('header.saved')}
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
        className={cn(menuItemClass, 'border-t border-line-soft text-danger')}
      >
        {t('header.signOut')}
      </button>
    </Dropdown>
  );
}
