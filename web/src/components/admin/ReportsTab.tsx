import { Link, useNavigate, useSearch } from '@tanstack/react-router';
import { useState } from 'react';
import { useAdminListReports } from '@/api/generated/endpoints/admin/admin';
import type { ReportResponse, ReportStatus } from '@/api/generated/model';
import { reportReasonLabels } from '@/components/chat/ReportDialog';
import { Pagination } from '@/components/Pagination';
import {
  Badge,
  Button,
  Card,
  EmptyState,
  Field,
  Modal,
  PageSpinner,
  Select,
} from '@/components/ui';
import { formatDate, timeAgo } from '@/lib/format';
import { ReviewReport } from './ReviewReport';

export function ReportsTab() {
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
          <Badge className="bg-amber-100 text-amber-800">{reportReasonLabels[r.reason]}</Badge>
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
