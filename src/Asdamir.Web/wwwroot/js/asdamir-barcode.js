// asdamir-barcode.js
// Loaded as an ES module by AsdamirBarcodeScanner.razor:  import("./_content/Asdamir.Web/js/asdamir-barcode.js")
//
// The scanner used to call a `window.BarcodeReader` object from a script no page loaded, so pressing
// Start threw in every application that had not added two script tags by hand. This module loads the
// Quagga library shipped next to it (see THIRD-PARTY-NOTICES.txt) from the application's own origin on
// first use. A host needs no script tag.
//
// CSP: a real module file plus one same-origin <script src> (script-src 'self'); no eval, no inline
// script. Decoding runs on the page's own thread (numOfWorkers: 0): Quagga's worker mode builds its
// worker from a blob: URL, which a `default-src 'self'` policy refuses.
//
// Quagga is one reader per page, so one scanner can be live at a time; starting a second stops the first.

let quagga;            // one library load per page
let active = null;     // { element, handler } of the live scanner

function loadQuagga() {
    if (typeof globalThis.Quagga?.init === "function") return Promise.resolve(globalThis.Quagga);

    quagga ??= new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = new URL("./quagga.min.js", import.meta.url).href;
        script.onload = () => typeof globalThis.Quagga?.init === "function"
            ? resolve(globalThis.Quagga)
            : reject(new Error("quagga.min.js loaded but did not define Quagga"));
        script.onerror = () => { quagga = undefined; reject(new Error("quagga.min.js could not be loaded")); };
        document.head.appendChild(script);
    });
    return quagga;
}

/**
 * Opens the camera inside `element` and reports every decoded barcode to the component.
 * Resolves "started", or the reason it could not start: "library" (the reader script is unavailable),
 * "unsupported" (no camera API — an insecure origin or an old browser), "denied" (permission refused),
 * "nocamera" (no camera, or it is in use), "failed" (anything else).
 */
export async function start(dotNetRef, element, readers) {
    if (!element) return "failed";
    stop();
    if (!navigator.mediaDevices?.getUserMedia) return "unsupported";

    let Quagga;
    try { Quagga = await loadQuagga(); } catch { return "library"; }

    const outcome = await new Promise(resolve => {
        Quagga.init({
            inputStream: { type: "LiveStream", target: element, constraints: { facingMode: "environment" } },
            decoder: { readers: readers?.length ? readers : ["code_128_reader", "ean_reader", "ean_8_reader"] },
            numOfWorkers: 0,
            locate: true,
            // Measured on EAN-13 images with bars 2 to 5 pixels wide in a 640x480 frame: the library's
            // defaults (half-sampled, "medium" patches) read one of the four sizes; this pair read all four.
            locator: { halfSample: false, patchSize: "large" },
        }, err => {
            if (!err) return resolve("started");
            const name = err.name || "";
            if (name === "NotAllowedError" || name === "SecurityError") resolve("denied");
            else if (name === "NotSupportedError") resolve("unsupported");
            else if (name === "NotFoundError" || name === "NotReadableError" || name === "OverconstrainedError") resolve("nocamera");
            else resolve("failed");
        });
    });
    if (outcome !== "started") { try { Quagga.stop(); } catch { /* nothing was started */ } return outcome; }

    // The reader reports the same barcode on every frame it stays in view; pass it on once, and again
    // only after a different code or a pause.
    let last = "", lastAt = 0;
    const handler = data => {
        const code = data?.codeResult?.code;
        if (!code) return;
        const now = Date.now();
        if (code === last && now - lastAt < 1500) { lastAt = now; return; }
        last = code; lastAt = now;
        dotNetRef.invokeMethodAsync("OnBarcodeDetectedInternal", code).catch(() => { /* circuit gone */ });
    };
    Quagga.onDetected(handler);
    Quagga.start();
    active = { element, handler };
    element.setAttribute("data-asd-barcode", "scanning");
    return "started";
}

/** Stops the live scanner, releases the camera and empties the viewport. */
export function stop() {
    if (!active) return;
    const { element, handler } = active;
    active = null;
    const Quagga = globalThis.Quagga;
    try { Quagga.offDetected(handler); } catch { /* already detached */ }
    try { Quagga.stop(); } catch { /* already stopped */ }
    // Quagga leaves its <video> and overlay <canvas> behind; a later start would add a second pair.
    element.querySelectorAll("video").forEach(v => {
        v.srcObject?.getTracks().forEach(t => t.stop());
        v.srcObject = null;
    });
    element.replaceChildren();
    element.removeAttribute("data-asd-barcode");
}
