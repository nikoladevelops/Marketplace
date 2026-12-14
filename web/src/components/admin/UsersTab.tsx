import { Link } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useAdminListUsers } from '@/api/generated/endpoints/admin/admin';
import type { AdminUserResponse } from '@/api/generated/model';
import { Pagination, useKeepPageInRange } from '@/components/Pagination';
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Input,
  Modal,
  PageSpinner,
  Select,
  cn,
} from '@/components/ui';
import { formatDate } from '@/lib/format';
import { ManageUser } from './ManageUser';
import { limits } from '@/lib/limits';

type UserFilter = 'all' | 'reported' | 'banned';

export function UsersTab() {
  const { t } = useTranslation();
  const [search, setSearch] = useState('');
  const [query, setQuery] = useState('');
  const [role, setRole] = useState('');
  const [filter, setFilter] = useState<UserFilter>('all');
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<AdminUserResponse | null>(null);

  const users = useAdminListUsers(
    {
      search: query || undefined,
      role: role || undefined,
      reported: filter === 'reported' || undefined,
      banned: filter === 'banned' || undefined,
      page,
      pageSize: 20,
    },
    { query: { placeholderData: (previous) => previous } },
  );
  useKeepPageInRange(page, users.data?.totalPages, setPage);

  function submit(e: FormEvent) {
    e.preventDefault();
    setPage(1);
    setQuery(search.trim());
  }

  return (
    <div className="space-y-4">
      <Card className="py-4">
        <form onSubmit={submit} className="flex flex-wrap items-center gap-3">
          <Input
            className="sm:max-w-xs"
            type="search"
            maxLength={limits.search}
            aria-label={t('admin.searchPlaceholder')}
            placeholder={t('admin.searchPlaceholder')}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Select
            className="w-auto"
            aria-label={t('admin.columns.roles')}
            value={role}
            onChange={(e) => {
              setRole(e.target.value);
              setPage(1);
            }}
          >
            <option value="">{t('admin.anyRole')}</option>
            {(['Seller', 'Premium', 'Admin'] as const).map((r) => (
              <option key={r} value={r}>
                {t(`roles.${r}`)}
              </option>
            ))}
          </Select>
          <Select
            className="w-auto"
            aria-label={t('admin.status')}
            value={filter}
            onChange={(e) => {
              setFilter(e.target.value as UserFilter);
              setPage(1);
            }}
          >
            <option value="all">{t('admin.everyone')}</option>
            <option value="reported">{t('admin.withReports')}</option>
            <option value="banned">{t('common.suspended')}</option>
          </Select>
          <Button type="submit" variant="secondary">
            {t('common.search')}
          </Button>
        </form>
      </Card>

      {users.isPending ? (
        <PageSpinner />
      ) : users.isError ? (
        <ErrorBox>{errorMessage(users.error)}</ErrorBox>
      ) : users.data?.totalCount === 0 ? (
        <EmptyState title={t('admin.noUsers')} />
      ) : (
        <Card className="overflow-x-auto p-0">
          <table className="w-full min-w-[44rem] text-left text-sm">
            <thead className="border-b border-line bg-subtle text-xs text-muted uppercase">
              <tr>
                <th className="px-4 py-3">{t('admin.columns.user')}</th>
                <th className="px-4 py-3">{t('admin.columns.roles')}</th>
                <th className="px-4 py-3">{t('admin.columns.ads')}</th>
                <th className="px-4 py-3">{t('admin.columns.reports')}</th>
                <th className="px-4 py-3">{t('admin.columns.blockedBy')}</th>
                <th className="px-4 py-3">{t('admin.columns.joined')}</th>
                <th className="hidden px-4 py-3 sm:table-cell" />
              </tr>
            </thead>
            <tbody className="divide-y divide-line-soft">
              {users.data?.items.map((u) => (
                <tr key={u.id} className={cn(u.status === 'Banned' && 'bg-red-50/50')}>
                  <td className="px-4 py-3">
                    <Link
                      to="/users/$userName"
                      params={{ userName: u.userName }}
                      className="inline-block py-1 font-medium hover:underline"
                    >
                      {u.userName}
                    </Link>
                    <p className="text-xs text-muted">{u.email}</p>
                    {/* On phones the last column is off screen: the button sits here instead. */}
                    <Button
                      variant="secondary"
                      size="sm"
                      className="mt-2 sm:hidden"
                      onClick={() => setSelected(u)}
                    >
                      {t('admin.manage')}
                    </Button>
                  </td>
                  <td className="space-x-1 px-4 py-3">
                    {u.roles.map((r) => (
                      <Badge key={r}>{t(`roles.${r}`, { defaultValue: r })}</Badge>
                    ))}
                    {u.status === 'Banned' && (
                      <Badge className="bg-red-100 text-danger">{t('common.suspended')}</Badge>
                    )}
                  </td>
                  <td className="px-4 py-3">{u.adCount}</td>
                  <td className="px-4 py-3">
                    {u.reportCount}
                    {u.pendingReportCount > 0 && (
                      <span className="ml-1 text-xs font-semibold text-danger">
                        {t('admin.pending', { count: u.pendingReportCount })}
                      </span>
                    )}
                  </td>
                  <td className="px-4 py-3">{u.blockedByCount}</td>
                  <td className="px-4 py-3 text-muted">{formatDate(u.createdAtUtc)}</td>
                  <td className="hidden px-4 py-3 text-right sm:table-cell">
                    <Button variant="secondary" size="sm" onClick={() => setSelected(u)}>
                      {t('admin.manage')}
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </Card>
      )}
      {users.data && (
        <Pagination page={users.data.page} totalPages={users.data.totalPages} onChange={setPage} />
      )}

      <Modal
        open={selected !== null}
        onClose={() => setSelected(null)}
        title={t('admin.manageTitle', { name: selected?.userName ?? '' })}
      >
        {selected && (
          <ManageUser
            user={users.data?.items.find((u) => u.id === selected.id) ?? selected}
            onDone={() => setSelected(null)}
          />
        )}
      </Modal>
    </div>
  );
}
