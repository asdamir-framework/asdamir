// asdamir-download.js
// Loaded as an ES module:  import("./_content/Asdamir.Web/js/asdamir-download.js")
//
// File-download helpers for package components. Components used to call window globals
// (`enterpriseUtils.downloadFile`, a bare `downloadFile`) that no script in the package defined under
// that name, so every export button threw. The package ships its own implementation here, and a host
// needs no script tag for it.
//
// CSP: a real module file (script-src 'self'); no eval, no inline script, no markup injection.

function click(href, filename) {
    const link = document.createElement("a");
    link.href = href;
    link.download = filename || "download";
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
}

/** Saves text content as a file download. */
export function downloadText(filename, content, mime) {
    const url = URL.createObjectURL(new Blob([content ?? ""], { type: mime || "text/plain" }));
    click(url, filename);
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Saves a data: URL (an exported image or document) as a file download. */
export function downloadDataUrl(dataUrl, filename) {
    if (!dataUrl) return;
    click(dataUrl, filename);
}

// Files received from the server and not yet offered to the user, by the id the server chose.
const received = new Map();
const discarded = new Set();

/**
 * Receives the content of a .NET stream reference and KEEPS it; nothing is offered to the user yet. The
 * bytes arrive from the server in pieces and are collected here (the BROWSER holds the whole file). The
 * server then decides: saveReceived when everything it meant to send arrived, discardReceived otherwise —
 * so a transfer that failed or stopped early is never saved as a file. Returns the number of bytes received.
 *
 * expectedLength: the announced size, or a negative number when the server does not know it.
 */
export async function receiveStream(id, streamRef, expectedLength) {
    // The default limit of a stream reference is 512 KB; anything larger is refused unless a limit is given.
    const stream = await streamRef.stream(Number.MAX_SAFE_INTEGER);
    const blob = await new Response(stream).blob();
    if (discarded.delete(id)) return -1;
    if (expectedLength >= 0 && blob.size !== expectedLength) {
        throw new Error(`incomplete file: ${blob.size} of ${expectedLength} bytes received`);
    }
    received.set(id, blob);
    return blob.size;
}

/** Offers a received file to the user as a download. */
export function saveReceived(id, filename, mime) {
    const blob = received.get(id);
    if (!blob) throw new Error("no received file under this id");
    received.delete(id);
    const url = URL.createObjectURL(blob.slice(0, blob.size, mime || "application/octet-stream"));
    click(url, filename);
    // Long enough for the browser to have started saving a large file from the object URL.
    setTimeout(() => URL.revokeObjectURL(url), 60000);
}

/** Drops a received file, or one still arriving, without offering it. */
export function discardReceived(id) {
    if (!received.delete(id)) discarded.add(id);
}
