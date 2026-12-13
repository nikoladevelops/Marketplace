# Marketplace

A second-hand marketplace. People post ads with photos and a location, browse and search them, chat with sellers in real time, and block or report people. Admins manage users and reports. An optional local AI model writes a draft listing from your photos.

The repository has two parts:

| Folder | What it is                                                                                        |
| ------ | ------------------------------------------------------------------------------------------------- |
| `api/` | REST API: .NET 11 Minimal APIs, EF Core + PostgreSQL, ASP.NET Core Identity, SignalR. Has tests. |
| `web/` | React app that talks to the API: Vite+, TanStack Router + Query, Tailwind, Zustand.               |

(The original ASP.NET MVC version was fully ported and removed. It is still in the git history, on the `master` branch.)

## Run it locally

You need the **.NET 11 SDK**, **Node 26** and **Docker**. Docker is only used to run Postgres.

**One time**, from the repository root:

```sh
docker compose up -d          # Postgres 18 on localhost:5433. It restarts with Docker, so you rarely run this again.
cd web && npm install         # web app dependencies
```

Optional: `cp .env.example .env` and fill in the AI settings (see below).

### From Rider

Open `Marketplace.slnx`. In the run configuration dropdown (top right), pick **API + Web** and press ▶. The run configurations are shared from the `.run/` folder.

- **API** runs on http://localhost:5080. Before it starts, it runs **Postgres** (`docker compose up -d --wait`), so the database is always up. On startup it updates the database schema and creates the dev users.
- **Web** runs on http://localhost:5173 and opens in your browser.
- **Seed demo ads** fills the database with demo users and 30 ads (the `seed:demo` command below).

You can also run **API** alone, for example to debug it with breakpoints, or **Web** alone.

### From a terminal

```sh
# terminal 1
cd api/src/Marketplace.Api
dotnet run

# terminal 2
cd web
npm run dev
```

Open http://localhost:5173. The dev server forwards `/api`, `/files` and `/hubs` to the API, so the browser sees a single site and the sign-in cookie just works.

### Accounts and demo data

**Dev accounts** (Development only), all with the password `Passw0rd!`:

| User      | Can do                                      |
| --------- | ------------------------------------------- |
| `seller`  | A normal user: 20 ads, chat, block, report  |
| `premium` | Like seller, with up to 40 ads              |
| `admin`   | Everything, plus the admin panel            |

**Demo ads**: in `api/src/Marketplace.Api`, run `dotnet run -- seed:demo --count 30`. This creates 8 demo users (`demo_maria`, `demo_georgi`, ..., with the same password) and 30 ads with 1 to 3 photos each:
- online, the photos are downloaded from Wikimedia Commons (LoremFlickr as a fallback)
- offline, plain coloured placeholder photos are generated instead

**API docs**: http://localhost:5080/scalar lets you try every endpoint from the browser (Development only).

### Configuration

Settings are read in this order, and later sources win:

1. `appsettings.json`: safe defaults, committed.
2. `appsettings.Development.json`: the local Docker database and dev users, committed. These are dev-only values, not secrets.
3. `.env` at the repository root: your own machine's settings, **git-ignored**. Copy it from `.env.example`.
4. Real environment variables: used by servers and CI.

A nested setting such as `Ai:Model` is written `Ai__Model` in `.env` and in environment variables. That is how .NET maps nested settings to flat variable names.

Settings for a real server:

| Setting | What it does |
| --- | --- |
| `ReverseProxy__TrustedNetworks__0=172.18.0.0/16` | Behind Caddy or nginx: trust `X-Forwarded-For` only from this network. Without it the headers are ignored, so a client cannot fake its IP address to dodge rate limits. |
| `DataProtection__CertificatePath`, `DataProtection__CertificatePassword` | A `.pfx` certificate that encrypts the cookie and token signing keys stored in the database. |
| `RateLimits__*` | Limits per user or IP, see `RateLimitOptions` in `RateLimits.cs`. |
| `Chat__NewConversationsPerDay` | New conversations one user may start per day (default 20). |
| `Challenge__MaxNumber` | Difficulty of the registration and login check (default 100000, about a second in a browser). |

### AI listing drafts (optional)

The "✨ Fill in with AI" button works with any OpenAI-compatible server. For LM Studio, start its local server, load a vision model and set this in `.env`:

```
Ai__Endpoint=http://localhost:1234/v1
Ai__ApiKey=lm-studio
Ai__Model=google/gemma-4-e4b
```

Use the exact model id that LM Studio shows. Tested with Gemma 4 E4B:
- about 8 seconds per photo
- the right category for most photos
- the dropdown can only receive one of the existing categories, because the answer is forced into a JSON schema

The API turns the model's hidden "thinking" off (`Ai__ReasoningEffort`, default `None`). Otherwise it spends its whole answer budget thinking and the answer gets cut off.

A local model answers only a few requests at a time, so at most `Ai__MaxConcurrentRequests` (default 2) run at once. Others wait up to `Ai__QueueTimeoutSeconds` (default 20) and then get `503 ai_busy`.

Without these settings the API answers `503 ai_not_configured` and everything else keeps working.

## Everyday commands

### Maintenance commands (`cd api/src/Marketplace.Api`)

| Task                                      | Command                                                                              |
| ----------------------------------------- | ------------------------------------------------------------------------------------ |
| List all commands                         | `dotnet run -- help`                                                                 |
| Demo users and ads                        | `dotnet run -- seed:demo --count 30` (add `--user anna` to give all ads to one user) |
| Create a user                             | `dotnet run -- user:create --username anna --email anna@example.com --role Admin`    |
| Give / remove a role                      | `dotnet run -- user:give-role --user anna --role Premium` (or `user:remove-role`)    |
| List users                                | `dotnet run -- user:list --search ann`                                               |
| Start over with an empty database (dev)   | `dotnet run -- db:reset --force` (also deletes uploaded photos)                      |

Roles are `Seller` (everyone), `Premium` and `Admin`. Changing a role signs that user out everywhere, so the new permissions apply immediately.

### API development (`cd api`)

| Task                                    | Command                                                                                  |
| --------------------------------------- | ---------------------------------------------------------------------------------------- |
| Run all tests (needs Docker)            | `dotnet test`                                                                            |
| Add a migration after changing entities | `dotnet tool restore` (once), then `dotnet ef migrations add <Name> --project src/Marketplace.Api --output-dir Infrastructure/Database/Migrations` |
| Apply migrations by hand                | `dotnet ef database update --project src/Marketplace.Api`                                |
| See the SQL a migration will run        | `dotnet ef migrations script --project src/Marketplace.Api`                              |
| Undo the last (unapplied) migration     | `dotnet ef migrations remove --project src/Marketplace.Api`                              |
| Wipe the whole Postgres container       | `docker compose down -v && docker compose up -d` (from the repository root)              |

These commands are the same on Linux, macOS and Windows.

### Web (`cd web`)

| Task                                     | Command                                                         |
| ---------------------------------------- | --------------------------------------------------------------- |
| Dev server                               | `npm run dev`                                                   |
| Lint + format check (fix: `--fix`)       | `npx vp check`                                                  |
| Type-check                               | `npx tsc --noEmit`                                              |
| Unit tests                               | `npx vp test run`                                               |
| Production build (`dist/`)               | `npm run build`                                                 |
| Regenerate the API client (API running)  | `npm run api:sync`                                              |

`npm run api:sync` downloads `openapi.json` from the running API and regenerates `src/api/generated/` with Orval: typed functions and React Query hooks for every endpoint. Run it whenever an API endpoint or contract changes. Never edit the generated files by hand.

## How it fits together

```
Browser ──► web (React) ──fetch / SignalR──► api (/api, /hubs/chat, /files) ──EF Core──► PostgreSQL
                                                 └── optional ──► OpenAI-compatible AI server
```

### API (`api/src/Marketplace.Api`)

- `Domain/`: the entities (`AppUser`, `Ad`, `AdImage`, `ChatMessage`, `ChatReport`, `UserBlock`, ...) and their rules (lengths, limits).
- `Features/<Feature>/`: one folder per feature, holding its endpoints, request and response types, and logic. Auth, Ads, Uploads, Profiles, Chat, Admin, Ai, Recommendations and Categories each have one.
- `Infrastructure/`: technical plumbing:
  - `Database/`: `AppDbContext`, migrations and seed data
  - `Auth/`: session checks and rate limits
  - `Storage/`: file storage and image validation
  - `Seeding/`: dev users and demo ads
  - `Cli/`: the `dotnet run -- <command>` maintenance commands
- `Program.cs`: wires everything together. Read it top to bottom to see the request pipeline.

The tests (`api/tests/Marketplace.Api.IntegrationTests`) start the real API in memory against a real Postgres in Docker (Testcontainers) and call it over HTTP, the same way the web app does.

### Web (`web/src`)

- `routes/`: one file per page. The URL structure is the folder structure (`routes/ads/$adId/edit.tsx` → `/ads/42/edit`).
- `api/generated/`: generated API client. `api/fetcher.ts` is the single place that performs requests and turns error responses into `ApiError`.
- `components/`: shared UI.
- `lib/`: auth, chat connection, route guards, formatting, and the recently-viewed store.

**State**: data from the server (ads, users, messages) lives in **TanStack Query**, which caches, refetches and deduplicates requests. Browser-only data (recently viewed ads) lives in a small **Zustand** store saved to localStorage. Filters live in the URL, so searches can be shared and the back button works. SignalR events update the Query cache directly, so the inbox, the unread badge and open chats refresh without polling.

## Security

- **Sessions**: the web app uses an HttpOnly, SameSite=Lax cookie (`marketplace_session`) that JavaScript cannot read. Mobile clients can use bearer tokens (`/api/auth/login` without `useCookies`).
- **Instant revocation**: every request checks the user's status and security stamp. Banning a user, changing roles, changing the password and "sign out everywhere" all end existing sessions immediately, including open SignalR connections.
- **Bots and brute force**: registering needs a solved proof-of-work challenge (a second of hashing in the browser, like ALTCHA, without a third-party service). After 3 wrong passwords the login needs one as well. There is no hard lockout: user names are public, so a lockout would let anyone lock every seller out. Login, registration, uploads, AI, messages, search, new ads and contact reveals are rate limited per user, or per IP address (IPv6 per /64 network).
- **Uploads**: the API reads the actual file bytes, not the file name or the declared type, and accepts only JPEG, PNG and WebP up to 5 MB. Every picture is decoded and saved again as a fresh JPEG of at most 1600 px. This removes the GPS position and other metadata, applies the camera rotation, and rejects damaged files and "decompression bombs" (tiny files that claim gigantic dimensions). Stored names are random, and files are served with `nosniff` and a sandboxing CSP. Request bodies are limited to 1 MB, except for the upload endpoints.
- **Authorization** is enforced by the API (ad owner or admin, chat participant, admin-only routes). The web app's route guards only make the UI friendlier.
- **Admins** cannot suspend, delete or change the roles of themselves or other admins, so one stolen admin account cannot lock the others out. Demoting an admin is a server command (`user:remove-role`).
- **Chat abuse**: an ad's owner can only reply, never write first, so nobody can spam strangers. Messages are only sent over REST, so the rate limit always applies; the SignalR hub only pushes events and accepts no calls. One user can start at most 20 new conversations a day, and can keep at most 10 hub connections open. Only a chat where the other person actually wrote can be reported.
- **SQL injection**: every query goes through EF Core, which sends user input as parameters. The one piece of SQL (a lock, in `AppDbContext.LockUserAsync`) uses an interpolated `FormattableString`, which EF Core also turns into a parameter. Search terms are escaped for `LIKE`, so `%` and `_` are plain characters.
- **XSS**: React escapes all text, and the app never renders raw HTML.
- **Prompt injection**: the AI model only gets the photos (no user text, no tools, no data). It is told to ignore instructions written in a photo, and must say whether the photos show an item at all. Photos of only text, screenshots or blank pictures are refused (`422 ai_no_item`), so a note cannot make it invent a listing.
- **AI output** is treated as untrusted text: strict JSON, and the category must be an existing one. Invisible characters and markup are removed, and the length is capped. Whole sentences are dropped if they contain links, emails, phone numbers or @handles, talk about the listing or the model, or repeat the model's instructions. The result only fills in the form, and the user reviews it before saving. These rules were tested against Gemma 4 E4B with attack photos.
- **Ads and profiles**: links are not allowed (the classic "pay the deposit at <link>" scam). Invisible characters (zero-width spaces, right-to-left overrides) are removed from every text users write.
- **Contact privacy**: phone and email are hidden unless the owner opts in. Even then, ad and profile pages show them masked; the real value takes a click on "Show contact details" by a signed-in user, and that request is rate limited, so bots cannot collect every seller's number.
- **Login redirects** only go to paths on this site, which prevents open redirects.
