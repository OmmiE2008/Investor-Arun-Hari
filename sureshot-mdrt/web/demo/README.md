# Clickable demo

One HTML file built from the real web app (agent and admin screens), with sample answers instead of a server.

- `router.tsx` stands in for Next's links and navigation. `mock.ts` answers the API calls from `data.json` and keeps changes until the page is reloaded.
- `data.json` holds answers recorded from a local test database with invented people.
- Build: `node demo/build.mjs <out.html>` (needs `esbuild`; set `ESBUILD=/path/to/node_modules/esbuild` if it is not installed here).
