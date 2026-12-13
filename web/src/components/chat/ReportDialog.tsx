import { useState, type FormEvent } from 'react';
import { errorMessage } from '@/api/fetcher';
import { useReportThread } from '@/api/generated/endpoints/chat/chat';
import { ReportReason } from '@/api/generated/model';
import { Button, ErrorBox, Field, Modal, Select, Textarea } from '@/components/ui';

export const reportReasonLabels: Record<ReportReason, string> = {
  Spam: 'Spam',
  Harassment: 'Harassment',
  Scam: 'Scam or fraud',
  InappropriateContent: 'Inappropriate content',
  Other: 'Other',
};

const minLength = 20;
const maxLength = 500;

export function ReportDialog({
  open,
  onClose,
  adId,
  partner,
  onReported,
}: {
  open: boolean;
  onClose: () => void;
  adId: number;
  partner: string;
  onReported: () => void;
}) {
  const report = useReportThread();
  const [reason, setReason] = useState<ReportReason>('Scam');
  const [description, setDescription] = useState('');

  async function submit(e: FormEvent) {
    e.preventDefault();
    await report.mutateAsync({ adId, partnerUserName: partner, data: { reason, description } });
    setDescription('');
    onClose();
    onReported();
  }

  return (
    <Modal open={open} onClose={onClose} title={`Report your chat with ${partner}`}>
      <form onSubmit={(e) => void submit(e).catch(() => undefined)} className="space-y-4">
        <Field label="Reason">
          <Select value={reason} onChange={(e) => setReason(e.target.value as ReportReason)}>
            {Object.values(ReportReason).map((r) => (
              <option key={r} value={r}>
                {reportReasonLabels[r]}
              </option>
            ))}
          </Select>
        </Field>
        <Field
          label="What happened?"
          hint={`${description.length}/${maxLength} (at least ${minLength} characters)`}
        >
          <Textarea
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            maxLength={maxLength}
          />
        </Field>
        <p className="text-xs text-muted">
          An administrator will be able to read this conversation to review your report.
        </p>
        {report.error && <ErrorBox>{errorMessage(report.error)}</ErrorBox>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="danger"
            loading={report.isPending}
            disabled={description.trim().length < minLength}
          >
            Send report
          </Button>
        </div>
      </form>
    </Modal>
  );
}
