import { useNavigate } from '@tanstack/react-router';
import { limits } from '@/lib/limits';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage, succeeded } from '@/api/fetcher';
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
  const { t } = useTranslation();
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

  // Runs an action and refreshes the lists either way. A failure shows its error below (from the
  // mutation); the result says whether it worked, so the dialog only closes on success.
  // Earlier errors are cleared first: a failed suspension must not stay on screen after a role change worked.
  const run = async (action: () => Promise<unknown>) => {
    for (const mutation of [ban, unban, addRole, removeRole, remove]) mutation.reset();
    const ok = await succeeded(action());
    await refresh();
    return ok;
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
        <Notice>{isSelf ? t('admin.ownAccount') : t('admin.otherAdmin')}</Notice>
      )}

      <section className="space-y-2">
        <h3 className="text-sm font-semibold">{t('admin.rolesTitle')}</h3>
        <div className="flex flex-wrap gap-2">
          {(['Premium', 'Admin'] as const).map((role) => (
            <Button
              key={role}
              size="sm"
              variant={user.roles.includes(role) ? 'primary' : 'secondary'}
              // A suspended account cannot become an admin (admins could then never lift it).
              disabled={isSelf || isAdmin || (role === 'Admin' && banned)}
              loading={
                (addRole.isPending && addRole.variables?.role === role) ||
                (removeRole.isPending && removeRole.variables?.role === role)
              }
              onClick={() => toggleRole(role)}
            >
              {user.roles.includes(role)
                ? `✓ ${t(`roles.${role}`)}`
                : t('admin.makeRole', { role: t(`roles.${role}`) })}
            </Button>
          ))}
        </div>
        <p className="text-xs text-muted">{t('admin.rolesHint')}</p>
      </section>

      {canModerate && (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t('admin.suspension')}</h3>
          {banned ? (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg bg-red-50 p-3 text-sm">
              <span>
                {t('admin.suspendedSince', {
                  time: user.bannedAtUtc ? timeAgo(user.bannedAtUtc) : '',
                })}
                {user.banReason && <>: “{user.banReason}”</>}
              </span>
              <Button
                size="sm"
                variant="secondary"
                loading={unban.isPending}
                onClick={() => run(() => unban.mutateAsync({ userId: user.id }))}
              >
                {t('admin.liftSuspension')}
              </Button>
            </div>
          ) : (
            <div className="space-y-2">
              <Textarea
                className="min-h-16"
                placeholder={t('admin.reasonPlaceholder')}
                value={reason}
                maxLength={limits.adminReason}
                onChange={(e) => setReason(e.target.value)}
              />
              <Button
                size="sm"
                variant="danger"
                loading={ban.isPending}
                onClick={() =>
                  run(() =>
                    ban.mutateAsync({ userId: user.id, data: { reason: reason.trim() || null } }),
                  ).then((ok) => ok && setReason(''))
                }
              >
                {t('admin.suspend')}
              </Button>
              <p className="text-xs text-muted">{t('admin.suspendHint')}</p>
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
          {t('admin.viewReports', { count: user.reportCount, name: user.userName })}
        </Button>
      )}

      {history.data && history.data.length > 0 && (
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t('admin.history')}</h3>
          <ul className="max-h-40 space-y-1 overflow-y-auto text-sm">
            {history.data.map((h, i) => (
              <li
                key={i}
                className="flex flex-wrap justify-between gap-x-3 rounded bg-subtle px-3 py-1.5"
              >
                <span>
                  <span
                    className={
                      h.action === 'Ban' ? 'font-medium text-danger' : 'font-medium text-accent'
                    }
                  >
                    {h.action === 'Ban' ? t('common.suspended') : t('admin.restored')}
                  </span>
                  {h.reason && <span className="text-muted"> · {h.reason}</span>}
                </span>
                <span className="shrink-0 text-xs text-muted">
                  {h.adminUserName ?? t('admin.deletedAdmin')} · {formatDate(h.performedAtUtc)}
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}

      {canModerate && (
        <section className="space-y-2 border-t border-line-soft pt-4">
          {confirmDelete ? (
            <div className="flex flex-wrap items-center gap-2 text-sm">
              <span className="text-danger">
                {t('admin.deleteConfirm', { name: user.userName })}
              </span>
              <Button
                size="sm"
                variant="danger"
                loading={remove.isPending}
                onClick={() =>
                  run(() => remove.mutateAsync({ userId: user.id })).then((ok) => ok && onDone())
                }
              >
                {t('admin.yesDelete')}
              </Button>
              <Button size="sm" variant="ghost" onClick={() => setConfirmDelete(false)}>
                {t('common.cancel')}
              </Button>
            </div>
          ) : (
            <Button
              size="sm"
              variant="ghost"
              className="text-danger"
              onClick={() => setConfirmDelete(true)}
            >
              {t('admin.deleteAccount')}
            </Button>
          )}
        </section>
      )}

      {error && <ErrorBox>{errorMessage(error)}</ErrorBox>}
    </div>
  );
}
