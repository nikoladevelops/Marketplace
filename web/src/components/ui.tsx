import { useTranslation } from 'react-i18next';
import { twMerge } from 'tailwind-merge';
import {
  createContext,
  useContext,
  useEffect,
  useId,
  useRef,
  useState,
  type ButtonHTMLAttributes,
  type InputHTMLAttributes,
  type ReactNode,
  type SelectHTMLAttributes,
  type TextareaHTMLAttributes,
} from 'react';

// Joins class names; when two Tailwind classes conflict (w-full vs w-auto) the later one wins.
export const cn = (...classes: (string | false | null | undefined)[]) =>
  twMerge(classes.filter(Boolean).join(' '));

type Variant = 'primary' | 'secondary' | 'ghost' | 'danger';

const variants: Record<Variant, string> = {
  primary: 'bg-brand-600 text-white hover:bg-brand-700 shadow-sm',
  secondary: 'bg-card text-ink ring-1 ring-line hover:bg-subtle shadow-sm',
  ghost: 'text-ink hover:bg-fill',
  danger: 'bg-red-600 text-white hover:bg-red-700 shadow-sm',
};

// The look of a button, for links that look like one (<Link className={buttonClass()}>): a <button>
// inside an <a> is invalid HTML, and screen readers announce it twice.
export const buttonClass = ({
  variant = 'primary',
  size = 'md',
  className,
}: { variant?: Variant; size?: 'sm' | 'md'; className?: string } = {}) =>
  cn(
    'inline-flex items-center justify-center gap-2 rounded-lg font-medium transition-colors disabled:opacity-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-brand-500',
    size === 'sm' ? 'px-3 py-1.5 text-sm' : 'px-4 py-2.5 text-sm sm:py-2',
    variants[variant],
    className,
  );

export function Button({
  variant = 'primary',
  size = 'md',
  loading,
  className,
  children,
  disabled,
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: Variant;
  size?: 'sm' | 'md';
  loading?: boolean;
}) {
  return (
    <button
      type="button"
      {...props}
      disabled={disabled || loading}
      className={buttonClass({ variant, size, className })}
    >
      {loading && <Spinner className="size-4" />}
      {children}
    </button>
  );
}

// text-base on phones: iOS Safari zooms into the page when an input smaller than 16px gets focus.
const fieldClass =
  'w-full rounded-lg border border-line-strong bg-card px-3 py-2 text-base sm:text-sm shadow-sm placeholder:text-muted focus:border-brand-500 focus:outline-none focus:ring-2 focus:ring-brand-200 disabled:bg-subtle';

// Inside a <Field>, a control gets the id its label points to, and is described by the field's hint
// or error. Screen readers then announce "Title" as the name and the hint or error after it.
const FieldContext = createContext<{ id: string; noteId?: string; invalid: boolean } | null>(null);

function useFieldProps() {
  const field = useContext(FieldContext);
  return field
    ? { id: field.id, 'aria-describedby': field.noteId, 'aria-invalid': field.invalid || undefined }
    : {};
}

export const Input = ({ className, ...props }: InputHTMLAttributes<HTMLInputElement>) => (
  <input {...useFieldProps()} {...props} className={cn(fieldClass, className)} />
);

export const Textarea = ({ className, ...props }: TextareaHTMLAttributes<HTMLTextAreaElement>) => (
  <textarea {...useFieldProps()} {...props} className={cn(fieldClass, 'min-h-28', className)} />
);

export const Select = ({ className, ...props }: SelectHTMLAttributes<HTMLSelectElement>) => (
  <select {...useFieldProps()} {...props} className={cn(fieldClass, 'pr-8', className)} />
);

// Label + one control (Input, Textarea or Select) + error or hint line.
export function Field({
  label,
  error,
  hint,
  children,
}: {
  label: string;
  error?: string;
  hint?: ReactNode;
  children: ReactNode;
}) {
  const id = useId();
  const noteId = error || hint ? `${id}-note` : undefined;
  return (
    <div className="space-y-1.5">
      <label htmlFor={id} className="block text-sm font-medium text-ink">
        {label}
      </label>
      <FieldContext value={{ id, noteId, invalid: Boolean(error) }}>{children}</FieldContext>
      {error ? (
        <p id={noteId} className="text-sm text-danger">
          {error}
        </p>
      ) : hint ? (
        <p id={noteId} className="text-xs text-muted">
          {hint}
        </p>
      ) : null}
    </div>
  );
}

export const Card = ({ className, children }: { className?: string; children: ReactNode }) => (
  <div className={cn('rounded-2xl bg-card p-5 shadow-sm ring-1 ring-line/70', className)}>
    {children}
  </div>
);

export const Badge = ({ className, children }: { className?: string; children: ReactNode }) => (
  <span
    className={cn(
      'inline-flex items-center rounded-full bg-fill px-2.5 py-0.5 text-xs font-medium text-ink',
      className,
    )}
  >
    {children}
  </span>
);

export const Spinner = ({ className }: { className?: string }) => (
  <svg
    className={cn('animate-spin text-current', className ?? 'size-6')}
    viewBox="0 0 24 24"
    fill="none"
    aria-hidden
  >
    <circle cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="3" opacity="0.25" />
    <path
      d="M22 12a10 10 0 0 0-10-10"
      stroke="currentColor"
      strokeWidth="3"
      strokeLinecap="round"
    />
  </svg>
);

export const PageSpinner = () => (
  <div className="flex justify-center py-24 text-brand-600">
    <Spinner className="size-8" />
  </div>
);

export const ErrorBox = ({ children }: { children: ReactNode }) => (
  <div
    role="alert"
    className="rounded-lg bg-red-50 px-4 py-3 text-sm text-danger ring-1 ring-red-200"
  >
    {children}
  </div>
);

export const Notice = ({ children }: { children: ReactNode }) => (
  <div className="rounded-lg bg-brand-50 px-4 py-3 text-sm text-accent ring-1 ring-brand-200">
    {children}
  </div>
);

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="rounded-2xl border-2 border-dashed border-line px-6 py-14 text-center">
      <p className="font-medium text-ink">{title}</p>
      {children && <div className="mt-2 text-sm text-muted">{children}</div>}
    </div>
  );
}

// Native <dialog>: focus trapping and Escape-to-close come for free.
export function Modal({
  open,
  onClose,
  title,
  children,
}: {
  open: boolean;
  onClose: () => void;
  title: string;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  const ref = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) dialog.showModal();
    if (!open && dialog.open) dialog.close();
  }, [open]);

  return (
    <dialog
      ref={ref}
      onClose={onClose}
      onClick={(e) => e.target === ref.current && onClose()}
      className="m-auto max-h-[calc(100dvh-2rem)] w-[min(36rem,calc(100vw-2rem))] rounded-2xl bg-card p-0 text-ink shadow-xl backdrop:bg-slate-900/40 dark:ring-1 dark:ring-line"
    >
      <div className="p-5 sm:p-6">
        <div className="mb-4 flex items-start justify-between gap-4">
          <h2 className="text-lg font-semibold">{title}</h2>
          <button
            onClick={onClose}
            className="rounded-md p-1 text-muted hover:bg-fill"
            aria-label={t('common.close')}
          >
            ✕
          </button>
        </div>
        {open && children}
      </div>
    </dialog>
  );
}

export function Avatar({
  url,
  name,
  size = 40,
}: {
  url?: string | null;
  name: string;
  size?: number;
}) {
  // A missing file (deleted, or a restored backup without photos) shows the initial, not a broken image.
  const [failedUrl, setFailedUrl] = useState<string | null>(null);
  return url && url !== failedUrl ? (
    <img
      src={url}
      alt=""
      width={size}
      height={size}
      onError={() => setFailedUrl(url)}
      className="shrink-0 rounded-full object-cover"
      style={{ width: size, height: size }}
    />
  ) : (
    <span
      aria-hidden
      className="inline-flex shrink-0 items-center justify-center rounded-full bg-brand-100 font-semibold uppercase text-accent"
      style={{ width: size, height: size, fontSize: Math.max(12, size * 0.4) }}
    >
      {name.slice(0, 1)}
    </span>
  );
}

export const menuItemClass =
  'block w-full px-4 py-2 text-left text-sm hover:bg-subtle disabled:opacity-50 disabled:hover:bg-transparent';

// A button that opens a small list of links and actions (account menu, chat actions). It is a
// disclosure, not an ARIA "menu": that role promises arrow-key navigation between menuitems, while
// these are ordinary links and buttons reached with Tab. Escape closes it and returns focus to the button.
export function Dropdown({
  label,
  trigger,
  triggerClassName,
  children,
}: {
  label: string;
  trigger: ReactNode;
  triggerClassName?: string;
  children: ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const id = useId();

  useEffect(() => {
    if (!open) return;
    const closeOnOutsideClick = (e: MouseEvent) => {
      if (!ref.current?.contains(e.target as Node)) setOpen(false);
    };
    const closeOnEscape = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return;
      setOpen(false);
      button.current?.focus();
    };
    document.addEventListener('click', closeOnOutsideClick);
    document.addEventListener('keydown', closeOnEscape);
    return () => {
      document.removeEventListener('click', closeOnOutsideClick);
      document.removeEventListener('keydown', closeOnEscape);
    };
  }, [open]);

  return (
    <div ref={ref} className="relative">
      <button
        ref={button}
        type="button"
        onClick={() => setOpen(!open)}
        aria-label={label}
        aria-expanded={open}
        aria-controls={id}
        className={triggerClassName}
      >
        {trigger}
      </button>
      {open && (
        <div
          id={id}
          className="absolute right-0 z-10 mt-2 w-56 overflow-hidden rounded-xl bg-card py-1 shadow-lg ring-1 ring-line"
          onClick={() => setOpen(false)}
        >
          {children}
        </div>
      )}
    </div>
  );
}

// The round ‹ › buttons on the sides of a photo. Pressing one must not start a drag or swipe on the
// photo underneath (see Lightbox), hence the stopped pointer events.
export function ArrowButton({
  side,
  label,
  onClick,
  className,
}: {
  side: 'left' | 'right';
  label: string;
  onClick: () => void;
  className?: string;
}) {
  return (
    <button
      onClick={onClick}
      onPointerDown={(e) => e.stopPropagation()}
      onDoubleClick={(e) => e.stopPropagation()}
      aria-label={label}
      className={cn(
        'absolute top-1/2 flex size-10 -translate-y-1/2 items-center justify-center rounded-full bg-card/85 text-xl shadow hover:bg-card',
        side === 'left' ? 'left-3' : 'right-3',
        className,
      )}
    >
      {side === 'left' ? '‹' : '›'}
    </button>
  );
}
