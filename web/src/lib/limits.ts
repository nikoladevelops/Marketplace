// Text and photo limits, the same as the API's (api/src/Marketplace.Api/Domain). The API enforces them
// on every request; here they only stop typing at the limit and drive the character counters.
export const limits = {
  adTitle: 35,
  adDescription: { min: 20, max: 250 },
  adLocation: 100,
  adImages: 4,
  userName: { min: 3, max: 15 },
  email: 100,
  password: { min: 8, max: 100 },
  profileDescription: 250,
  chatMessage: 1000,
  report: { min: 20, max: 500 },
  adminReason: 500,
} as const;

// Letters and digits; '_', '-' and '.' only between them (the API's RegisterRequest rule).
export const userNamePattern = /^[a-zA-Z0-9]+([_.-][a-zA-Z0-9]+)*$/;
