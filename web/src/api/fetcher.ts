import { currentLanguage, i18n } from '@/i18n';

// Every generated API call goes through this function (see orval.config.ts).
// It sends the session cookie and the chosen language, parses JSON, and turns error responses into ApiError.

export type ProblemDetails = {
  status?: number;
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
};

export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? i18n.t('common.requestFailed', { status }));
    this.status = status;
    this.problem = problem;
  }

  get code() {
    return this.problem.code;
  }

  // Validation errors keyed by field, with the first letter lower-cased so
  // "Title" (from data annotations) and "title" (from manual checks) match form fields.
  get fieldErrors(): Record<string, string> {
    const out: Record<string, string> = {};
    for (const [key, messages] of Object.entries(this.problem.errors ?? {})) {
      const field = key.charAt(0).toLowerCase() + key.slice(1);
      if (messages[0]) out[field] = messages[0];
    }
    return out;
  }
}

export async function apiFetch<T>(url: string, options: RequestInit = {}): Promise<T> {
  const headers = new Headers(options.headers);
  // The API answers in this language: error messages, chat notices and AI listings.
  headers.set('Accept-Language', currentLanguage());
  const response = await fetch(url, { ...options, headers, credentials: 'same-origin' });

  if (!response.ok) {
    let problem: ProblemDetails = { status: response.status };
    try {
      problem = { ...problem, ...((await response.json()) as ProblemDetails) };
    } catch {
      // Not JSON (e.g. a proxy error page); keep the status only.
    }
    if (response.status === 429 && !problem.detail) {
      problem.detail = i18n.t('common.tooManyRequests');
    }
    throw new ApiError(response.status, problem);
  }

  if (response.status === 204 || response.headers.get('content-length') === '0') {
    return undefined as T;
  }

  const text = await response.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

// For mutations whose error the component already shows (mutation.error): true when the request
// worked. Saves a try/catch around every button click, and no promise is left unhandled.
export const succeeded = (request: Promise<unknown>) =>
  request.then(
    () => true,
    () => false,
  );

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const firstField = Object.values(error.fieldErrors)[0];
    return firstField ?? error.message;
  }
  return error instanceof Error ? error.message : i18n.t('common.somethingWentWrong');
}
