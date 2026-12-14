import { describe, expect, it } from 'vite-plus/test';
import openapi from '../../openapi.json';
import { limits, userNamePattern } from './limits';

// limits.ts repeats the API's rules so forms can stop typing at the limit. These checks compare it
// with the API's own description (openapi.json, refreshed by `npm run api:update`), so a limit
// changed on one side only fails here instead of confusing users.
type Field = { minLength?: number; maxLength?: number; pattern?: string };
const schemas = openapi.components.schemas as unknown as Record<
  string,
  { properties: Record<string, Field> }
>;
const field = (schema: string, property: string) => schemas[schema]!.properties[property]!;

describe('limits match the API', () => {
  it.each([
    ['AdWriteRequest', 'title', undefined, limits.adTitle],
    ['AdWriteRequest', 'description', limits.adDescription.min, limits.adDescription.max],
    ['AdWriteRequest', 'location', undefined, limits.adLocation],
    ['BanRequest', 'reason', undefined, limits.adminReason],
    ['ChangePasswordRequest', 'newPassword', limits.password.min, limits.password.max],
    ['DeleteAccountRequest', 'password', undefined, limits.password.max],
    ['LoginRequest', 'login', undefined, limits.login],
    ['RegisterRequest', 'userName', limits.userName.min, limits.userName.max],
    ['RegisterRequest', 'email', undefined, limits.email],
    ['RegisterRequest', 'password', limits.password.min, limits.password.max],
    ['ReportThreadRequest', 'description', limits.report.min, limits.report.max],
    ['SendMessageRequest', 'body', undefined, limits.chatMessage],
    ['UpdateProfileRequest', 'description', undefined, limits.profileDescription],
    ['UpdateProfileRequest', 'phoneNumber', undefined, limits.phone],
  ] as const)('%s.%s', (schema, property, min, max) => {
    const rule = field(schema, property);
    expect(rule.maxLength).toBe(max);
    if (min !== undefined) expect(rule.minLength).toBe(min);
  });

  it('user name pattern', () => {
    expect(field('RegisterRequest', 'userName').pattern).toBe(userNamePattern.source);
  });
});
