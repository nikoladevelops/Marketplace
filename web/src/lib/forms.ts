import { ApiError, errorMessage } from '@/api/fetcher';

// After a failed submit: the messages that belong next to an input, or otherwise one general message
// under `generalKey` (a rate limit, a server error, ...), so the user always sees what went wrong.
export function formErrors(error: unknown, generalKey = 'form'): Record<string, string> {
  const fields = error instanceof ApiError ? error.fieldErrors : {};
  return Object.keys(fields).length > 0 ? fields : { [generalKey]: errorMessage(error) };
}
