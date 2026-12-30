"use client";

/** Last resort, when even the page frame failed. It must not depend on anything else in the app. */
export default function GlobalError() {
  return (
    <html lang="en">
      <body style={{ fontFamily: "system-ui, sans-serif", padding: 24, maxWidth: 480, margin: "0 auto" }}>
        <h1>Sureshot MDRT</h1>
        <p>The app had a problem and could not open.</p>
        <button type="button" style={{ font: "inherit", padding: "12px 18px" }} onClick={() => window.location.assign("/home")}>Open the app again</button>
      </body>
    </html>
  );
}
