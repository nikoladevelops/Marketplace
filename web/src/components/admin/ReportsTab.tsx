import { Link, useNavigate, useSearch } from '@tanstack/react-router';
import { useState } from 'react';
import { Trans, useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useAdminListReports } from '@/api/generated/endpoints/admin/admin';
import type { ReportResponse, ReportStatus } from '@/api/generated/model';
import { Pagination, useKeepPageInRange } from '@/components/Pagination';
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Modal,
  PageSpinner,
  Select,
} from '@/components/ui';
import { formatDate, timeAgo } from '@/lib/format';
import { ReviewReport } from './ReviewReport';

export function ReportsTab() {
  const { t } = useTranslation();
  const { reportedUserId, reportedUserName } = useSearch({ from: '/admin' });
  const navigate = useNavigate({ from: '/admin' });
  // Looking at one user's reports: show all of them, not only pending ones.
  const [status, setStatus] = useState<ReportStatus | ''>(reportedUserId ? '' : 'Pending');
  const [page, setPage] = useState(1);
  const [openId, setOpenId] = useState<number | null>(null);
  const reports = useAdminListReports(
    { status: status || undefined, reportedUserId, page, pageSize: 20 },
    { query: { placeholderData: (previous) => previous } },
  );
  useKeepPageInRange(page, reports.data?.totalPages, setPage);

  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-end gap-4 py-4">
        <Field label={t('admin.status')}>
          <Select
            className="w-auto"
            value={status}
            onChange={(e) => {
              setStatus(e.target.value as ReportStatus | '');
              setPage(1);
            }}
          >
            <option value="Pending">{t('admin.statusPending')}</option>
            <option value="Resolved">{t('admin.statusResolved')}</option>
            <option value="">{t('admin.statusAll')}</option>
          </Select>
        </Field>
        {reportedUserId && (
          <span className="inline-flex items-center gap-2 rounded-full bg-brand-50 px-3 py-1.5 text-sm text-accent ring-1 ring-brand-200">
            {t('admin.reportsAbout', { name: reportedUserName ?? t('admin.oneUser') })}
            <button
              aria-label={t('admin.showAllReports')}
              onClick={() => {
                setPage(1);
                void navigate({ search: { tab: 'reports' } });
              }}
              className="text-accent hover:underline"
            >
              ✕
            </button>
          </span>
        )}
      </Card>

      {reports.isPending ? (
        <PageSpinner />
      ) : reports.isError ? (
        <ErrorBox>{errorMessage(reports.error)}</ErrorBox>
      ) : reports.data?.totalCount === 0 ? (
        <EmptyState title={t('admin.noReports')}>{t('admin.noReportsHint')} 🎉</EmptyState>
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

      <Modal open={openId !== null} onClose={() => setOpenId(null)} title={t('admin.reviewTitle')}>
        {openId !== null && <ReviewReport id={openId} onDone={() => setOpenId(null)} />}
      </Modal>
    </div>
  );
}

function ReportRow({ report: r, onOpen }: { report: ReportResponse; onOpen: () => void }) {
  const { t } = useTranslation();
  return (
    <Card className="flex flex-wrap items-start justify-between gap-4">
      <div className="min-w-0 flex-1 space-y-1">
        <div className="flex flex-wrap items-center gap-2">
          <Badge className="bg-amber-100 text-amber-800">{t(`reportReasons.${r.reason}`)}</Badge>
          {r.status === 'Resolved' && (
            <Badge className={r.actionTaken === 'Banned' ? 'bg-red-100 text-danger' : ''}>
              {r.actionTaken === 'Banned' ? t('admin.userSuspended') : t('admin.dismissed')}
            </Badge>
          )}
          <span className="text-xs text-muted">{timeAgo(r.createdAtUtc)}</span>
        </div>
        <p className="text-sm">
          <Trans
            i18nKey="admin.reportLine"
            values={{ reporter: r.reporterUserName, reported: r.reportedUserName, ad: r.adTitle }}
            components={{
              b: <span className="font-medium" />,
              a: (
                <Link
                  to="/ads/$adId"
                  params={{ adId: String(r.adId) }}
                  className="text-accent hover:underline"
                />
              ),
            }}
          />
        </p>
        <p className="line-clamp-2 text-sm text-muted">{r.description}</p>
        {r.reviewedByUserName && (
          <p className="text-xs text-muted">
            {t('admin.reviewedBy', { name: r.reviewedByUserName })}
            {r.reviewedAtUtc && ` · ${formatDate(r.reviewedAtUtc)}`}
          </p>
        )}
      </div>
      <Button variant="secondary" size="sm" onClick={onOpen}>
        {r.status === 'Pending' ? t('admin.review') : t('admin.viewChat')}
      </Button>
    </Card>
  );
}
