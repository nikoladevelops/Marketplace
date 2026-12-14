import { describe, expect, it } from 'vitest';
import { ApiError } from '@/api/fetcher';
import { formErrors } from './forms';

describe('formErrors', () => {
  it('puts validation messages next to their inputs', () => {
    const error = new ApiError(400, { errors: { Title: ['Too short.'], price: ['Too low.'] } });
    expect(formErrors(error)).toEqual({ title: 'Too short.', price: 'Too low.' });
  });

  it('shows errors without fields (rate limits, server errors) as one general message', () => {
    const error = new ApiError(429, { detail: 'Too many requests. Please wait a moment.' });
    expect(formErrors(error, 'newPassword')).toEqual({
      newPassword: 'Too many requests. Please wait a moment.',
    });
  });

  it('handles network failures, which are not API errors', () => {
    expect(formErrors(new TypeError('Failed to fetch'))).toEqual({ form: 'Failed to fetch' });
  });

  // A form shows inputs for some fields only. An error about another one (the map pin's latitude,
  // say) must not vanish, or the submit button seems to do nothing.
  it('shows errors about fields the form does not have as the general message', () => {
    const error = new ApiError(400, {
      errors: { Title: ['Too short.'], Latitude: ['Out of range.'] },
    });
    expect(formErrors(error, 'form', ['title', 'price'])).toEqual({
      title: 'Too short.',
      form: 'Out of range.',
    });
  });
});
