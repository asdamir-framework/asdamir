// asdamir-session-activity.js
// Loaded as an ES module by AutoLogoutService:  import("./_content/Asdamir.Web/js/asdamir-session-activity.js")
//
// Tells the server-side inactivity timer that the user is still there. The service used to call a
// `window.SecurityFramework` object that no file anywhere defined, so the call threw, monitoring never
// started, and a host that relied on the inactivity sign-out got neither the warning nor the sign-out.
//
// CSP: a real module file (script-src 'self'); no eval, no inline script.

const EVENTS = ["pointerdown", "pointermove", "keydown", "wheel", "scroll", "touchstart"];
const MIN_INTERVAL_MS = 1000;      // the server needs "recently active", not every mouse move

let current = null;                // { handler, onVisible }

/** Starts reporting user activity to `dotNetRef.RecordActivity()`, at most once a second. */
export function register(dotNetRef) {
    unregister();
    let last = 0;
    const handler = () => {
        const now = Date.now();
        if (now - last < MIN_INTERVAL_MS) return;
        last = now;
        dotNetRef.invokeMethodAsync("RecordActivity").catch(() => { /* circuit gone */ });
    };
    // Returning to the tab is not activity by itself, but the next real event must not be throttled away.
    const onVisible = () => { if (document.visibilityState === "visible") last = 0; };
    for (const name of EVENTS) window.addEventListener(name, handler, { passive: true, capture: true });
    document.addEventListener("visibilitychange", onVisible);
    current = { handler, onVisible };
}

/** Stops reporting. */
export function unregister() {
    if (!current) return;
    for (const name of EVENTS) window.removeEventListener(name, current.handler, { capture: true });
    document.removeEventListener("visibilitychange", current.onVisible);
    current = null;
}
