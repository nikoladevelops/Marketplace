import { useQueryClient } from '@tanstack/react-query';
import { Link, createFileRoute, useNavigate } from '@tanstack/react-router';
import { useState, type FormEvent } from 'react';
import { errorMessage } from '@/api/fetcher';
import {
  useAdminAddRole,
  useAdminBanUser,
  useAdminDeleteUser,
  useAdminGetBanHistory,
  useAdminGetReportChat,
  useAdminListReports,
  useAdminListUsers,
  useAdminRemoveRole,
  useAdminResolveReport,
  useAdminUnbanUser,
} from '@/api/generated/endpoints/admin/admin';
import { ReportStatus, type AdminUserResponse, type ReportResponse } from '@/api/generated/model';
import { Pagination } from '@/components/Pagination';
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Input,
  Modal,
  PageSpinner,
  Select,
  Textarea,
  cn,
} from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { formatDate, formatTime, timeAgo } from '@/lib/format';
import { requireAdmin } from '@/lib/guards';

// The tab and the "reports about one user" filter live in the URL.
type AdminSearch = { tab: 'users' | 'reports'; reportedUserId?: string; reportedUserName?: string };

export const Route = createFileRoute('/admin')({
  validateSearch: (s: Record<string, unknown>): AdminSearch => ({
    tab: s.tab === 'reports' ? 'reports' : 'users',
  }),
  beforeLoad: ({ context, location }) => requireAdmin(context.queryClient, location.href),
  component: Admin,
});

// Every admin mutation changes lists on this page; refetching all admin queries keeps them in sync.
function useRefreshAdmin() {
  const queryClient = useQueryClient();
  return () =>
    queryClient.invalidateQueries({
      predicate: (q) => String(q.queryKey[0]).startsWith('/api/admin'),
    });
}

function Admin() {
  const { tab } = Route.useSearch();
  const navigate = useNavigate({ from: '/admin' });
  const tabClass = (active: boolean) =>
    cn(
      'rounded-lg px-4 py-2 text-sm font-medium',
      active ? 'bg-white shadow-sm ring-1 ring-slate-200' : 'text-muted hover:text-ink',
    );

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <h1 className="text-2xl font-semibold">Admin panel</h1>
        <div className="flex gap-1 rounded-xl bg-slate-100 p-1">
          <button
            className={tabClass(tab === 'users')}
            onClick={() => navigate({ search: { tab: 'users' } })}
          >
            Users
          </button>
          <button
            className={tabClass(tab === 'reports')}
            onClick={() => navigate({ search: { tab: 'reports' } })}
          >
            Reports
          </button>
        </div>
      </div>
      {tab === 'users' ? <Users /> : <Reports />}
    </div>
  );
}

/* ---------------------------------- Users --------------------------------- */

type UserFilter = 'all' | 'reported' | 'banned';

function Users() {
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
            className="max-w-xs"
            placeholder="User name or email"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <Select
            className="w-auto"
            value={role}
            onChange={(e) => (setRole(e.target.value), setPage(1))}
          >
            <option value="">Any role</option>
            <option>Seller</option>
            <option>Premium</option>
            <option>Admin</option>
          </Select>
          <Select
            className="w-auto"
            value={filter}
            onChange={(e) => (setFilter(e.target.value as UserFilter), setPage(1))}
          >
            <option value="all">Everyone</option>
            <option value="reported">With pending reports</option>
            <option value="banned">Suspended</option>
          </Select>
          <Button type="submit" variant="secondary">
            Search
          </Button>
        </form>
      </Card>

      {users.isPending ? (
        <PageSpinner />
      ) : users.data?.totalCount === 0 ? (
        <EmptyState title="No users found" />
      ) : (
        <Card className="overflow-x-auto p-0">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-slate-200 bg-slate-50 text-xs text-muted uppercase">
              <tr>
                <th className="px-4 py-3">User</th>
                <th className="px-4 py-3">Roles</th>
                <th className="px-4 py-3">Ads</th>
                <th className="px-4 py-3">Reports</th>
                <th className="px-4 py-3">Blocked by</th>
                <th className="px-4 py-3">Joined</th>
                <th className="px-4 py-3" />
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {users.data?.items.map((u) => (
                <tr key={u.id} className={cn(u.status === 'Banned' && 'bg-red-50/50')}>
                  <td className="px-4 py-3">
                    <Link
                      to="/users/$userName"
                      params={{ userName: u.userName }}
                      className="font-medium hover:underline"
                    >
                      {u.userName}
                    </Link>
                    <p className="text-xs text-muted">{u.email}</p>
                  </td>
                  <td className="space-x-1 px-4 py-3">
                    {u.roles.map((r) => (
                      <Badge key={r}>{r}</Badge>
                    ))}
                    {u.status === 'Banned' && (
                      <Badge className="bg-red-100 text-red-700">Suspended</Badge>
                    )}
                  </td>
                  <td className="px-4 py-3">{u.adCount}</td>
                  <td className="px-4 py-3">
                    {u.reportCount}
                    {u.pendingReportCount > 0 && (
                      <span className="ml-1 text-xs font-semibold text-red-600">
                        ({u.pendingReportCount} pending)
                      </span>
                    )}
                  </td>
                  <td className="px-4 py-3">{u.blockedByCount}</td>
                  <td className="px-4 py-3 text-muted">{formatDate(u.createdAtUtc)}</td>
                  <td className="px-4 py-3 text-right">
                    <Button variant="secondary" size="sm" onClick={() => setSelected(u)}>
                      Manage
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
        title={`Manage ${selected?.userName ?? ''}`}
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

function ManageUser({ user, onDone }: { user: AdminUserResponse; onDone: () => void }) {
  const { user: me } = useCurrentUser();
  const refresh = useRefreshAdmin();
  const history = useAdminGetBanHistory(user.id);
  const ban = useAdminBanUser();
  const unban = useAdminUnbanUser();
  const addRole = useAdminAddRole();
  const removeRole = useAdminRemoveRole();
  const remove = useAdminDeleteUser();
  const [reason, setReason] = useState('');
  const [confirmDelete, setConfirmDelete] = useState(false);

  const navigate = useNavigate({ from: '/admin' });
  const isSelf = me?.id === user.id;
  const isAdmin = user.roles.includes('Admin');
  const banned = user.status === 'Banned';
  const error = ban.error ?? unban.error ?? addRole.error ?? removeRole.error ?? remove.error;

  const run = async (action: () => Promise<unknown>) => {
    try {
      await action();
    } finally {
      await refresh();
    }
  };

  const toggleRole = (role: string) =>
    run(() =>
      user.roles.includes(role)
        ? removeRole.mutateAsync({ userId: user.id, role })
        : addRole.mutateAsync({ userId: user.id, role }),
    );

  return (
    <div className="space-y-5">
      {isSelf && (
        <p className="text-sm text-muted">
          This is your own account: you cannot change your roles, ban or delete yourself.
        </p>
      )}

      <section className="space-y-2">
        <h3 className="text-sm font-semibold">Roles</h3>
        <div className="flex flex-wrap gap-2">
          {['Premium', 'Admin'].map((role) => (
            <Button
              key={role}
              size="sm"
              variant={user.roles.includes(role) ? 'primary' : 'secondary'}
              disabled={isSelf}
              loading={
                (addRole.isPending && addRole.variables?.role === role) ||
                (removeRole.isPending && removeRole.variables?.role === role)
              }
              onClick={() => toggleRole(role)}
            >
              {user.roles.includes(role) ? `✓ ${role}` : `Make ${role}`}
            </Button>
          ))}
        </div>
        <p className="text-xs text-muted">
          Changing roles signs the user out of every device so the new permissions apply at once.
        </p>
      </section>

      {!isSelf && !isAdmin && (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">Suspension</h3>
          {banned ? (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg bg-red-50 p-3 text-sm">
              <span>
                Suspended {user.bannedAtUtc && timeAgo(user.bannedAtUtc)}
                {user.banReason && <>: “{user.banReason}”</>}
              </span>
              <Button
                size="sm"
                variant="secondary"
                loading={unban.isPending}
                onClick={() => run(() => unban.mutateAsync({ userId: user.id }))}
              >
                Lift suspension
              </Button>
            </div>
          ) : (
            <div className="space-y-2">
              <Textarea
                className="min-h-16"
                placeholder="Reason (shown in the history)"
                value={reason}
                maxLength={500}
                onChange={(e) => setReason(e.target.value)}
              />
              <Button
                size="sm"
                variant="danger"
                loading={ban.isPending}
                onClick={() =>
                  run(() =>
                    ban.mutateAsync({ userId: user.id, data: { reason: reason.trim() || null } }),
                  ).then(() => setReason(''))
                }
              >
                Suspend user
              </Button>
              <p className="text-xs text-muted">
                Suspended users are signed out immediately and their ads are hidden.
              </p>
            </div>
          )}
        </section>
      )}

      {user.reportCount > 0 && (
        <Button
          variant="secondary"
          size="sm"
          onClick={() => {
            onDone();
            void navigate({
              search: { tab: 'reports', reportedUserId: user.id, reportedUserName: user.userName },
            });
          }}
        >
          View {user.reportCount} report{user.reportCount === 1 ? '' : 's'} about {user.userName}
        </Button>
      )}

      {history.data && history.data.length > 0 && (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">History</h3>
          <ul className="max-h-40 space-y-1 overflow-y-auto text-sm">
            {history.data.map((h, i) => (
              <li key={i} className="flex justify-between gap-3 rounded bg-slate-50 px-3 py-1.5">
                <span>
                  <span
                    className={
                      h.action === 'Ban' ? 'font-medium text-red-700' : 'font-medium text-brand-700'
                    }
                  >
                    {h.action === 'Ban' ? 'Suspended' : 'Restored'}
                  </span>
                  {h.reason && <span className="text-muted"> · {h.reason}</span>}
                </span>
                <span className="shrink-0 text-xs text-muted">
                  {h.adminUserName ?? 'deleted admin'} · {formatDate(h.performedAtUtc)}
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}

      {!isSelf && !isAdmin && (
        <section className="space-y-2 border-t border-slate-100 pt-4">
          {confirmDelete ? (
            <div className="flex flex-wrap items-center gap-2 text-sm">
              <span className="text-red-700">
                Delete {user.userName}, all ads, photos and chats?
              </span>
              <Button
                size="sm"
                variant="danger"
                loading={remove.isPending}
                onClick={() => run(() => remove.mutateAsync({ userId: user.id })).then(onDone)}
              >
                Yes, delete
              </Button>
              <Button size="sm" variant="ghost" onClick={() => setConfirmDelete(false)}>
                Cancel
              </Button>
            </div>
          ) : (
            <Button
              size="sm"
              variant="ghost"
              className="text-red-600"
              onClick={() => setConfirmDelete(true)}
            >
              Delete account…
            </Button>
          )}
        </section>
      )}

      {error && <ErrorBox>{errorMessage(error)}</ErrorBox>}
    </div>
  );
}

/* --------------------------------- Reports -------------------------------- */

function Reports() {
  const { reportedUserId, reportedUserName } = Route.useSearch();
  const navigate = useNavigate({ from: '/admin' });
  // Looking at one user's reports: show all of them, not only pending ones.
  const [status, setStatus] = useState<ReportStatus | ''>(reportedUserId ? '' : 'Pending');
  const [page, setPage] = useState(1);
  const [openId, setOpenId] = useState<number | null>(null);
  const reports = useAdminListReports(
    { status: status || undefined, reportedUserId, page, pageSize: 20 },
    { query: { placeholderData: (previous) => previous } },
  );

  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-end gap-4 py-4">
        <Field label="Status">
          <Select
            className="w-auto"
            value={status}
            onChange={(e) => (setStatus(e.target.value as ReportStatus | ''), setPage(1))}
          >
            <option value="Pending">Pending</option>
            <option value="Resolved">Resolved</option>
            <option value="">All</option>
          </Select>
        </Field>
        {reportedUserId && (
          <span className="inline-flex items-center gap-2 rounded-full bg-brand-50 px-3 py-1.5 text-sm text-brand-800 ring-1 ring-brand-200">
            Reports about {reportedUserName ?? 'one user'}
            <button
              aria-label="Show reports about everyone"
              onClick={() => (setPage(1), void navigate({ search: { tab: 'reports' } }))}
              className="text-brand-700 hover:text-brand-900"
            >
              ✕
            </button>
          </span>
        )}
      </Card>

      {reports.isPending ? (
        <PageSpinner />
      ) : reports.data?.totalCount === 0 ? (
        <EmptyState title="No reports here">Nothing to review. 🎉</EmptyState>
      ) : (
        <div className="space-y-3">
          {reports.data?.items.map((r) => (
            <ReportRow key={r.id} report={r} onOpen={() => setOpenId(r.id)} />
          ))}
        </div>
      )}
      {reports.data && (
        <Pagination
          page={reports.data.page}
          totalPages={reports.data.totalPages}
          onChange={setPage}
        />
      )}

      <Modal open={openId !== null} onClose={() => setOpenId(null)} title="Review report">
        {openId !== null && <ReviewReport id={openId} onDone={() => setOpenId(null)} />}
      </Modal>
    </div>
  );
}

function ReportRow({ report: r, onOpen }: { report: ReportResponse; onOpen: () => void }) {
  return (
    <Card className="flex flex-wrap items-start justify-between gap-4">
      <div className="min-w-0 flex-1 space-y-1">
        <div className="flex flex-wrap items-center gap-2">
          <Badge className="bg-amber-100 text-amber-800">{r.reason}</Badge>
          {r.status === 'Resolved' && (
            <Badge className={r.actionTaken === 'Banned' ? 'bg-red-100 text-red-700' : ''}>
              {r.actionTaken === 'Banned' ? 'User suspended' : 'Dismissed'}
            </Badge>
          )}
          <span className="text-xs text-muted">{timeAgo(r.createdAtUtc)}</span>
        </div>
        <p className="text-sm">
          <span className="font-medium">{r.reporterUserName}</span> reported{' '}
          <span className="font-medium">{r.reportedUserName}</span> about{' '}
          <Link
            to="/ads/$adId"
            params={{ adId: String(r.adId) }}
            className="text-brand-700 hover:underline"
          >
            {r.adTitle}
          </Link>
        </p>
        <p className="line-clamp-2 text-sm text-muted">{r.description}</p>
        {r.reviewedByUserName && (
          <p className="text-xs text-muted">
            Reviewed by {r.reviewedByUserName}
            {r.reviewedAtUtc && ` · ${formatDate(r.reviewedAtUtc)}`}
          </p>
        )}
      </div>
      <Button variant="secondary" size="sm" onClick={onOpen}>
        {r.status === 'Pending' ? 'Review' : 'View chat'}
      </Button>
    </Card>
  );
}

function ReviewReport({ id, onDone }: { id: number; onDone: () => void }) {
  const log = useAdminGetReportChat(id);
  const resolve = useAdminResolveReport();
  const refresh = useRefreshAdmin();

  if (log.isPending) return <PageSpinner />;
  if (log.error) return <ErrorBox>{errorMessage(log.error)}</ErrorBox>;

  const { report, messages } = log.data;

  async function act(action: 'Banned' | 'Dismissed') {
    try {
      await resolve.mutateAsync({ id, data: { action } });
      onDone();
    } finally {
      await refresh();
    }
  }

  return (
    <div className="space-y-4">
      <div className="rounded-lg bg-amber-50 p-3 text-sm">
        <p>
          <span className="font-medium">{report.reason}</span>: {report.description}
        </p>
      </div>

      <div className="max-h-80 space-y-2 overflow-y-auto rounded-lg border border-slate-200 p-3">
        {messages.length === 0 && <p className="text-center text-sm text-muted">No messages.</p>}
        {messages.map((m) => {
          const reported = m.senderUserName === report.reportedUserName;
          return (
            <div key={m.id} className={cn('flex flex-col', reported ? 'items-start' : 'items-end')}>
              <span className="px-1 text-[11px] text-muted">
                {m.senderUserName} · {formatDate(m.sentAtUtc)} {formatTime(m.sentAtUtc)}
              </span>
              <div
                className={cn(
                  'max-w-[85%] rounded-2xl px-3 py-1.5 text-sm whitespace-pre-wrap break-words',
                  reported ? 'bg-red-50 ring-1 ring-red-100' : 'bg-slate-100',
                )}
              >
                {m.body}
              </div>
            </div>
          );
        })}
      </div>

      {resolve.error && <ErrorBox>{errorMessage(resolve.error)}</ErrorBox>}

      {report.status === 'Pending' ? (
        <div className="flex flex-wrap justify-end gap-2">
          <Button
            variant="secondary"
            loading={resolve.isPending && resolve.variables?.data.action === 'Dismissed'}
            onClick={() => act('Dismissed')}
          >
            Dismiss
          </Button>
          <Button
            variant="danger"
            loading={resolve.isPending && resolve.variables?.data.action === 'Banned'}
            onClick={() => act('Banned')}
          >
            Suspend {report.reportedUserName}
          </Button>
        </div>
      ) : (
        <p className="text-right text-sm text-muted">
          Resolved: {report.actionTaken === 'Banned' ? 'user suspended' : 'dismissed'}.
        </p>
      )}
    </div>
  );
}
