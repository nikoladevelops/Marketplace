import { useState, type FormEvent } from 'react';
import { limits } from '@/lib/limits';
import { useTranslation } from 'react-i18next';
import { errorMessage, succeeded } from '@/api/fetcher';
import { useReportThread } from '@/api/generated/endpoints/chat/chat';
import { ReportReason } from '@/api/generated/model';
import { Button, ErrorBox, Field, Modal, Select, Textarea } from '@/components/ui';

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
  const { t } = useTranslation();
  const report = useReportThread();
  const [reason, setReason] = useState<ReportReason>('Scam');
  const [description, setDescription] = useState('');

  // An old error must not greet the user the next time the dialog opens.
  const close = () => {
    report.reset();
    onClose();
  };

  async function submit(e: FormEvent) {
    e.preventDefault();
    const sent = await succeeded(
      report.mutateAsync({ adId, partnerUserName: partner, data: { reason, description } }),
    );
    if (!sent) return; // the error is shown in the dialog
    setDescription('');
    close();
    onReported();
  }

  return (
    <Modal open={open} onClose={close} title={t('report.title', { name: partner })}>
      <form onSubmit={submit} className="space-y-4">
        <Field label={t('report.reason')}>
          <Select value={reason} onChange={(e) => setReason(e.target.value as ReportReason)}>
            {Object.values(ReportReason).map((r) => (
              <option key={r} value={r}>
                {t(`reportReasons.${r}`)}
              </option>
            ))}
          </Select>
        </Field>
        <Field
          label={t('report.whatHappened')}
          hint={t('report.hint', { length: description.length, ...limits.report })}
        >
          <Textarea
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            maxLength={limits.report.max}
          />
        </Field>
        <p className="text-xs text-muted">{t('report.adminNotice')}</p>
        {report.error && <ErrorBox>{errorMessage(report.error)}</ErrorBox>}
        <div className="flex justify-end gap-2">
          <Button variant="secondary" onClick={close}>
            {t('common.cancel')}
          </Button>
          <Button
            type="submit"
            variant="danger"
            loading={report.isPending}
            disabled={description.trim().length < limits.report.min}
          >
            {t('report.send')}
          </Button>
        </div>
      </form>
    </Modal>
  );
}
