import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { errorMessage } from '@/api/fetcher';
import {
  getGetThreadQueryKey,
  useBlockUser,
  useSharePhone,
  useUnblockUser,
} from '@/api/generated/endpoints/chat/chat';
import type { ThreadResponse } from '@/api/generated/model';
import { Dropdown, cn, menuItemClass } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';
import { addMessageToThread } from '@/lib/chat';
import { ReportDialog } from './ReportDialog';

// The "⋯" menu of a chat: share phone number, block/unblock, report.
// After each action the thread is reloaded, so the server decides what is allowed next.
export function ThreadActions({
  adId,
  partner,
  thread,
  onNotice,
}: {
  adId: number;
  partner: string;
  thread: ThreadResponse;
  onNotice: (text: string) => void;
}) {
  const { user } = useCurrentUser();
  const queryClient = useQueryClient();
  const block = useBlockUser();
  const unblock = useUnblockUser();
  const sharePhone = useSharePhone();
  const [reportOpen, setReportOpen] = useState(false);

  const reloadThread = () =>
    queryClient.invalidateQueries({ queryKey: getGetThreadQueryKey(adId, partner) });

  // Runs a menu action; a failure is shown as a notice above the chat.
  const run = (action: () => Promise<unknown>) => () =>
    void action()
      .then(reloadThread)
      .catch((e: unknown) => onNotice(errorMessage(e)));

  const canBlock = !thread.partner.isAdmin;

  return (
    <>
      <Dropdown
        label="More actions"
        trigger="⋯"
        triggerClassName="rounded-lg px-3 py-1.5 hover:bg-slate-100"
      >
        <button
          className={menuItemClass}
          disabled={!thread.canSharePhone}
          title={thread.canSharePhone ? undefined : 'Add a phone number in Settings first'}
          onClick={run(async () => {
            const message = await sharePhone.mutateAsync({ adId, partnerUserName: partner });
            if (user) addMessageToThread(queryClient, message, user.userName);
          })}
        >
          📞 Share my phone number
        </button>

        {canBlock && thread.isBlockedByMe && (
          <button
            className={menuItemClass}
            onClick={run(() => unblock.mutateAsync({ userName: partner }))}
          >
            Unblock {partner}
          </button>
        )}
        {canBlock && !thread.isBlockedByMe && (
          <button
            className={menuItemClass}
            onClick={run(() => block.mutateAsync({ userName: partner }))}
          >
            🚫 Block {partner}
          </button>
        )}

        {!thread.partner.isAdmin && (
          <button
            className={cn(menuItemClass, 'text-red-600')}
            disabled={!thread.canReport}
            onClick={() => setReportOpen(true)}
          >
            {thread.alreadyReported ? 'Reported' : '⚠️ Report this chat'}
          </button>
        )}
      </Dropdown>

      <ReportDialog
        open={reportOpen}
        onClose={() => setReportOpen(false)}
        adId={adId}
        partner={partner}
        onReported={() => {
          void reloadThread();
          onNotice('Report sent. An administrator will review this chat.');
        }}
      />
    </>
  );
}
