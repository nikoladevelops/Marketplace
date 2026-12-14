import { useTranslation } from 'react-i18next';
import { errorMessage, succeeded } from '@/api/fetcher';
import {
  useAdminGetReportChat,
  useAdminResolveReport,
} from '@/api/generated/endpoints/admin/admin';
import { Button, ErrorBox, PageSpinner, cn } from '@/components/ui';
import { useRefreshAdmin } from '@/lib/admin';
import { formatDate, formatTime } from '@/lib/format';

// The reported chat, read-only, with "Dismiss" and "Suspend" buttons.
// This dialog is the only place where an admin can read a private conversation.
export function ReviewReport({ id, onDone }: { id: number; onDone: () => void }) {
  const { t } = useTranslation();
  const log = useAdminGetReportChat(id);
  const resolve = useAdminResolveReport();
  const refresh = useRefreshAdmin();

  if (log.isPending) return <PageSpinner />;
  if (log.error) return <ErrorBox>{errorMessage(log.error)}</ErrorBox>;

  const { report, messages } = log.data;

  // On failure the dialog stays open and shows the error.
  async function act(action: 'Banned' | 'Dismissed') {
    const ok = await succeeded(resolve.mutateAsync({ id, data: { action } }));
    await refresh();
    if (ok) onDone();
  }

  return (
    <div className="space-y-4">
      <div className="rounded-lg bg-amber-50 p-3 text-sm">
        <p>
          <span className="font-medium">{t(`reportReasons.${report.reason}`)}</span>:{' '}
          {report.description}
        </p>
      </div>

      <div className="max-h-80 space-y-2 overflow-y-auto rounded-lg border border-line p-3">
        {messages.length === 0 && (
          <p className="text-center text-sm text-muted">{t('admin.noMessages')}</p>
        )}
        {messages.map((m) => {
          const reported = m.senderUserName === report.reportedUserName;
          return (
            <div key={m.id} className={cn('flex flex-col', reported ? 'items-start' : 'items-end')}>
              <span className="px-1 text-xs text-muted">
                {m.senderUserName} · {formatDate(m.sentAtUtc)} {formatTime(m.sentAtUtc)}
              </span>
              <div
                className={cn(
                  'max-w-[85%] rounded-2xl px-3 py-1.5 text-sm whitespace-pre-wrap break-words',
                  reported ? 'bg-red-50 ring-1 ring-red-100' : 'bg-fill',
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
            {t('admin.dismiss')}
          </Button>
          <Button
            variant="danger"
            loading={resolve.isPending && resolve.variables?.data.action === 'Banned'}
            onClick={() => act('Banned')}
          >
            {t('admin.suspendName', { name: report.reportedUserName })}
          </Button>
        </div>
      ) : (
        <p className="text-right text-sm text-muted">
          {report.actionTaken === 'Banned'
            ? t('admin.resolvedSuspended')
            : t('admin.resolvedDismissed')}
        </p>
      )}
    </div>
  );
}
