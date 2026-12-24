# NZ CareerPilot frontend

Use Node.js 24 and npm in this directory. Follow the [project guide](../README.md) to start the API.

```powershell
npm.cmd ci
npm.cmd run dev
```

Open the [local app](http://localhost:5173). Vite proxies /api and /health to http://localhost:5144. Production requires HTTPS, a same-origin API proxy and a fallback for client routes. Keep database credentials on the server.

## Using the app

1. Select Create account and confirm your email, or sign in with an existing account. Tokens live in memory. Reloading or closing the tab requires another sign-in. Sign out clears the local session and cache. Other devices retain their tokens.
2. Job seekers can add jobs from Dashboard. In Jobs, search titles, companies and descriptions, filter by location and status, and sort by date, title or company. The client filters all returned jobs and stores filters in the URL.
3. Open a job by title. Change its stage from the status menu or drag the handle at the top right of its card. Marking a job Applied only records progress. Submit the application separately. Deleting a job removes its application history.
4. Edit your display name in Profile. System, light and dark theme preferences persist locally. See [Workspaces](../docs/portals.md) for employer and administrator features.

## Tests

```powershell
npm.cmd run build
npm.cmd run lint
npm.cmd run test:unit
npm.cmd test
```

Playwright uses installed Chrome by default. To use Chromium, run `npx.cmd playwright install chromium` and set `$env:PW_CHANNEL='chromium'`. Only Playwright intercepts API calls. Its isolated fixtures avoid registration emails and Supabase writes. Development and production builds call the real API. Automated axe checks cover sign-in, the empty Dashboard and Jobs. Check screen reader behaviour manually.
