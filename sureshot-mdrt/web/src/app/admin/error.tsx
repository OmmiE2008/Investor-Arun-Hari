"use client";

/** The menu stays usable when one admin page has a fault. */
export default function AdminError({ reset }: { error: Error; reset: () => void }) {
  return (
    <div className="stack">
      <h1>This page had a problem</h1>
      <p className="muted" style={{ margin: 0 }}>Nothing you saved is lost. Open it again, or pick another page from the menu.</p>
      <div className="row"><button type="button" onClick={reset}>Try again</button><a className="button secondary" href="/admin">Go to Today</a></div>
    </div>
  );
}
