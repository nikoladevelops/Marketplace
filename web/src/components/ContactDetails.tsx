import { Link, useLocation } from '@tanstack/react-router';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { errorMessage } from '@/api/fetcher';
import { useRevealContact } from '@/api/generated/endpoints/profiles/profiles';
import type { ContactInfo } from '@/api/generated/model';
import { Button } from '@/components/ui';
import { useCurrentUser } from '@/lib/auth';

// A seller's phone and email. Other people first see them masked ("•••••••456"); a signed-in user
// can press "Show" to load the real values. That request is rate limited, so bots cannot collect
// every seller's number just by opening ads.
export function ContactDetails({
  userName,
  phone,
  email,
}: {
  userName: string;
  phone: ContactInfo | null;
  email: ContactInfo | null;
}) {
  const { t } = useTranslation();
  const { user } = useCurrentUser();
  const { pathname } = useLocation();
  const [wantsToSee, setWantsToSee] = useState(false);
  const revealed = useRevealContact(userName, {
    query: { enabled: wantsToSee, staleTime: Infinity },
  });

  if (!phone && !email) return null;

  const masked = phone?.isCensored || email?.isCensored;
  const real = revealed.data;

  return (
    <div className="space-y-2">
      {phone && (
        <Row
          label={t('contact.phone')}
          scheme="tel"
          value={real?.phone ?? phone.value}
          usable={!phone.isCensored || !!real?.phone}
        />
      )}
      {email && (
        <Row
          label={t('contact.email')}
          scheme="mailto"
          value={real?.email ?? email.value}
          usable={!email.isCensored || !!real?.email}
        />
      )}

      {masked &&
        !real &&
        (user ? (
          <Button
            variant="secondary"
            size="sm"
            className="w-full"
            loading={revealed.isFetching}
            onClick={() => setWantsToSee(true)}
          >
            {t('contact.show')}
          </Button>
        ) : (
          <Link
            to="/login"
            search={{ redirect: pathname }}
            className="block text-center text-sm text-brand-700 hover:underline"
          >
            {t('contact.signIn')}
          </Link>
        ))}

      {revealed.error && <p className="text-xs text-red-600">{errorMessage(revealed.error)}</p>}
    </div>
  );
}

function Row({
  label,
  scheme,
  value,
  usable,
}: {
  label: string;
  scheme: 'tel' | 'mailto';
  value: string;
  usable: boolean;
}) {
  return (
    <div className="flex items-center justify-between gap-3 rounded-lg bg-slate-50 px-3 py-2 text-sm">
      <span className="text-muted">{label}</span>
      {usable ? (
        <a
          href={`${scheme}:${value}`}
          className="min-w-0 truncate font-medium text-brand-700 hover:underline"
        >
          {value}
        </a>
      ) : (
        <span>{value}</span>
      )}
    </div>
  );
}
