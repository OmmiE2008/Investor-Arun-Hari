import { NextRequest, NextResponse } from "next/server";

/**
 * Same-origin proxy to the API. The refresh token never reaches browser JavaScript:
 * it is moved from API responses into an httpOnly cookie, and put back into
 * refresh and logout requests here on the server.
 */
const API = process.env.SURESHOT_API_URL ?? "http://localhost:5080";
const COOKIE = "ss_rt";
const NEEDS_REFRESH_TOKEN = new Set(["v1/auth/refresh", "v1/auth/logout"]);

async function handle(req: NextRequest, ctx: { params: Promise<{ path: string[] }> }) {
  const { path } = await ctx.params;
  const joined = path.join("/");
  if (!joined.startsWith("v1/") && joined !== "health") {
    return NextResponse.json({ code: "not_found" }, { status: 404 });
  }
  const url = `${API}/${joined}${req.nextUrl.search}`;

  const headers = new Headers();
  for (const h of ["authorization", "content-type", "accept-language"]) {
    const v = req.headers.get(h);
    if (v) headers.set(h, v);
  }
  const fwd = req.headers.get("x-forwarded-for") ?? "";
  if (fwd) headers.set("x-forwarded-for", fwd);

  let body: BodyInit | undefined;
  if (req.method !== "GET" && req.method !== "HEAD") {
    if (NEEDS_REFRESH_TOKEN.has(joined)) {
      body = JSON.stringify({ refreshToken: req.cookies.get(COOKIE)?.value ?? "" });
      headers.set("content-type", "application/json");
    } else {
      body = await req.arrayBuffer();
    }
  }

  let upstream: Response;
  try {
    upstream = await fetch(url, { method: req.method, headers, body, cache: "no-store", signal: AbortSignal.timeout(90_000) });
  } catch {
    // The API is restarting or cannot be reached. Answer in the same shape as every other error, so screens can offer "Try again".
    return NextResponse.json({ code: "api.unavailable", message: "The server is not answering. Please try again in a minute." }, { status: 503 });
  }
  const contentType = upstream.headers.get("content-type") ?? "";

  if (contentType.includes("application/json")) {
    const data = await upstream.json().catch(() => null);
    let refresh: string | undefined;
    let expires: string | undefined;
    if (data && typeof data === "object" && "refreshToken" in data && data.refreshToken) {
      refresh = data.refreshToken;
      expires = data.refreshTokenExpiresAt;
      delete data.refreshToken;
    }
    const res = NextResponse.json(data, { status: upstream.status });
    if (refresh) {
      res.cookies.set(COOKIE, refresh, {
        httpOnly: true,
        // Secure whenever the site is served over HTTPS (always, outside local development).
        secure: req.nextUrl.protocol === "https:" || req.headers.get("x-forwarded-proto") === "https",
        sameSite: "strict",
        path: "/api/proxy/v1/auth",
        expires: expires ? new Date(expires) : undefined,
      });
    }
    if (joined === "v1/auth/logout" || (joined === "v1/auth/refresh" && upstream.status === 401)) {
      res.cookies.delete({ name: COOKIE, path: "/api/proxy/v1/auth" });
    }
    return res;
  }

  const out = new NextResponse(upstream.body, { status: upstream.status });
  for (const h of ["content-type", "content-disposition"]) {
    const v = upstream.headers.get(h);
    if (v) out.headers.set(h, v);
  }
  if (joined === "v1/auth/logout") out.cookies.delete({ name: COOKIE, path: "/api/proxy/v1/auth" });
  return out;
}

export const GET = handle;
export const POST = handle;
export const PUT = handle;
export const PATCH = handle;
export const DELETE = handle;
