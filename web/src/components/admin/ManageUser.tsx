import { useNavigate } from '@tanstack/react-router';
import { useState } from 'react';
import { errorMessage } from '@/api/fetcher';
import {
  useAdminAddRole,
  useAdminBanUser,
  useAdminDeleteUser,
  useAdminGetBanHistory,
  useAdminRemoveRole,
  useAdminUnbanUser,
} from '@/api/generated/endpoints/admin/admin';
import type { AdminUserResponse } from '@/api/generated/model';
import { Button, ErrorBox, Notice, Textarea } from '@/components/ui';
import { useRefreshAdmin } from '@/lib/admin';
import { useCurrentUser } from '@/lib/auth';
import { formatDate, timeAgo } from '@/lib/format';

// Roles, suspension, history and deletion of one user (shown in a dialog).
export function ManageUser({ user, onDone }: { user: AdminUserResponse; onDone: () => void }) {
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
  const canModerate = !isSelf && !isAdmin;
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
      {(isSelf || isAdmin) && (
        <Notice>
          {isSelf
            ? 'This is your own account: you cannot change your roles, suspend or delete yourself.'
            : 'Administrators cannot change other administrators. Roles of an admin are changed on the server (dotnet run -- user:remove-role).'}
        </Notice>
      )}

      <section className="space-y-2">
        <h3 className="text-sm font-semibold">Roles</h3>
        <div className="flex flex-wrap gap-2">
          {['Premium', 'Admin'].map((role) => (
            <Button
              key={role}
              size="sm"
              variant={user.roles.includes(role) ? 'primary' : 'secondary'}
              disabled={isSelf || isAdmin}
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

      {canModerate && (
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

      {canModerate && (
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
