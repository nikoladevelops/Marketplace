import { ApiError, errorMessage } from '@/api/fetcher';

// After a failed submit: the messages that belong next to an input, or otherwise one general message
// under `generalKey` (a rate limit, a server error, ...), so the user always sees what went wrong.
// `shown` lists the fields the form has inputs for: an error about any other field joins the general
// message instead of vanishing (the submit button would seem to do nothing).
export function formErrors(
  error: unknown,
  generalKey = 'form',
  shown?: readonly string[],
): Record<string, string> {
  const fields = error instanceof ApiError ? error.fieldErrors : {};
  if (Object.keys(fields).length === 0) return { [generalKey]: errorMessage(error) };
  if (!shown) return fields;

  const result: Record<string, string> = {};
  const other: string[] = [];
  for (const [field, message] of Object.entries(fields)) {
    if (shown.includes(field)) result[field] = message;
    else other.push(message);
  }
  if (other.length > 0) result[generalKey] = other.join(' ');
  return result;
}
