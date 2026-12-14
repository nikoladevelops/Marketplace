import { createFileRoute, useNavigate } from '@tanstack/react-router';
import { useTranslation } from 'react-i18next';
import { ReportsTab } from '@/components/admin/ReportsTab';
import { UsersTab } from '@/components/admin/UsersTab';
import { cn } from '@/components/ui';
import { requireAdmin } from '@/lib/guards';
import { usePageTitle } from '@/lib/title';

// The tab and the "reports about one user" filter live in the URL, so they survive a reload.
type AdminSearch = { tab: 'users' | 'reports'; reportedUserId?: string; reportedUserName?: string };

const optionalString = (value: unknown) => (typeof value === 'string' ? value : undefined);

export const Route = createFileRoute('/admin')({
  validateSearch: (s: Record<string, unknown>): AdminSearch => ({
    tab: s.tab === 'reports' ? 'reports' : 'users',
    reportedUserId: optionalString(s.reportedUserId),
    reportedUserName: optionalString(s.reportedUserName),
  }),
  beforeLoad: ({ context, location }) => requireAdmin(context.queryClient, location.href),
  component: AdminPage,
});

function AdminPage() {
  const { t } = useTranslation();
  usePageTitle(t('admin.title'));
  const { tab } = Route.useSearch();
  const navigate = useNavigate({ from: '/admin' });

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <h1 className="text-2xl font-semibold">{t('admin.title')}</h1>
        <div className="flex gap-1 rounded-xl bg-fill p-1">
          <TabButton
            active={tab === 'users'}
            onClick={() => navigate({ search: { tab: 'users' } })}
          >
            {t('admin.users')}
          </TabButton>
          <TabButton
            active={tab === 'reports'}
            onClick={() => navigate({ search: { tab: 'reports' } })}
          >
            {t('admin.reports')}
          </TabButton>
        </div>
      </div>
      {tab === 'users' ? <UsersTab /> : <ReportsTab />}
    </div>
  );
}

function TabButton({
  active,
  onClick,
  children,
}: {
  active: boolean;
  onClick: () => void;
  children: string;
}) {
  return (
    <button
      onClick={onClick}
      aria-pressed={active}
      className={cn(
        'rounded-lg px-4 py-2 text-sm font-medium',
        active ? 'bg-card shadow-sm ring-1 ring-line' : 'text-muted hover:text-ink',
      )}
    >
      {children}
    </button>
  );
}
