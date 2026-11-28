// asdamir-ocr.js
// Loaded as an ES module by AsdamirOcrScanner.razor:  import("./_content/Asdamir.Web/js/asdamir-ocr.js")
//
// Text recognition in the browser with Tesseract.js. Everything it needs is shipped next to this module
// under ./ocr/ (see THIRD-PARTY-NOTICES.txt) and is loaded from the application's own origin: the library,
// its worker script, the WebAssembly engine and the language data for English, Turkish and Russian.
// Nothing is fetched from a CDN, and the image never leaves the browser.
//
// CSP: a real module file, one same-origin <script src>, and a worker started from a same-origin URL
// (script-src 'self'). The engine is WebAssembly, which a script policy must allow explicitly:
// script-src needs 'wasm-unsafe-eval'. It permits compiling WebAssembly only, not evaluating strings as
// script. No eval, no inline script.
//
// Large results travel to .NET as streams (the caller asks for an IJSStreamReference, and Blazor wraps
// the returned bytes or Blob): a page of text with line boxes, or a camera frame, is bigger than one
// interop message may be.

const base = new URL("./ocr/", import.meta.url).href;

let tesseract;          // one library load per page
let engine = null;      // { language, worker } — one worker, re-created when the language changes
let report = null;      // progress callback of the recognition in flight
const streams = new WeakMap();   // <video> → MediaStream

function loadTesseract() {
    if (typeof globalThis.Tesseract?.createWorker === "function") return Promise.resolve(globalThis.Tesseract);

    tesseract ??= new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = base + "tesseract.min.js";
        script.onload = () => typeof globalThis.Tesseract?.createWorker === "function"
            ? resolve(globalThis.Tesseract)
            : reject(new Error("tesseract.min.js loaded but did not define Tesseract"));
        script.onerror = () => { tesseract = undefined; reject(new Error("tesseract.min.js could not be loaded")); };
        document.head.appendChild(script);
    });
    return tesseract;
}

async function workerFor(language) {
    if (engine?.language === language) return engine.worker;
    await dispose();

    const Tesseract = await loadTesseract();
    const worker = await Tesseract.createWorker(language, 1 /* LSTM engine */, {
        workerPath: base + "worker.min.js",
        corePath: base + "tesseract-core-simd-lstm.wasm.js",
        langPath: base.replace(/\/$/, ""),
        workerBlobURL: false,          // a blob: worker is refused by default-src 'self'
        gzip: true,
        logger: m => report?.(m.status, m.progress),
    });
    engine = { language, worker };
    return worker;
}

function asStream(text) {
    return new TextEncoder().encode(text);
}

/**
 * Whether the recognition engine can run on this page: "ok", or "policy" when the page's script policy
 * does not allow WebAssembly. Asked first because the engine's worker does not report that failure — the
 * reading would simply never finish.
 */
export function check() {
    try {
        new WebAssembly.Module(new Uint8Array([0, 97, 115, 109, 1, 0, 0, 0]));   // the empty module
        return "ok";
    } catch {
        return "policy";
    }
}

/**
 * Reads the text in `image` (an <img> element) in the given language ("eng", "tur", "rus").
 * Progress is reported to `dotNetRef.OnOcrProgress(status, fraction)`.
 * Returns a stream of JSON: { text, confidence, milliseconds, lines: [{ text, confidence, x, y, width, height }] }.
 */
export async function recognize(image, language, dotNetRef) {
    const started = performance.now();
    let last = 0;
    report = (status, progress) => {
        const now = performance.now();
        if (now - last < 200 && progress < 1) return;     // a few updates a second is enough
        last = now;
        dotNetRef.invokeMethodAsync("OnOcrProgress", String(status ?? ""), Number(progress ?? 0)).catch(() => { /* circuit gone */ });
    };
    try {
        const worker = await workerFor(language);
        const { data } = await worker.recognize(image, {}, { text: true, blocks: true });
        const lines = [];
        for (const block of data.blocks ?? [])
            for (const paragraph of block.paragraphs ?? [])
                for (const line of paragraph.lines ?? []) {
                    const text = (line.text ?? "").trim();
                    if (!text) continue;
                    const b = line.bbox ?? {};
                    lines.push({
                        text, confidence: line.confidence ?? 0,
                        x: b.x0 ?? 0, y: b.y0 ?? 0, width: (b.x1 ?? 0) - (b.x0 ?? 0), height: (b.y1 ?? 0) - (b.y0 ?? 0),
                    });
                }
        return asStream(JSON.stringify({
            text: (data.text ?? "").trim(),
            confidence: data.confidence ?? 0,
            milliseconds: Math.round(performance.now() - started),
            lines,
        }));
    } finally {
        report = null;
    }
}

/**
 * Shows the camera in `video`. Resolves "started", or why it could not: "unsupported", "denied",
 * "nocamera", "failed" — the same reasons the barcode scanner reports.
 */
export async function startCamera(video) {
    if (!video) return "failed";
    if (!navigator.mediaDevices?.getUserMedia) return "unsupported";
    try {
        const stream = await navigator.mediaDevices.getUserMedia({
            video: { width: { ideal: 1280 }, height: { ideal: 720 }, facingMode: "environment" },
        });
        streams.set(video, stream);
        video.srcObject = stream;
        await video.play().catch(() => { /* autoplay attribute covers it */ });
        return "started";
    } catch (err) {
        const name = err?.name || "";
        if (name === "NotAllowedError" || name === "SecurityError") return "denied";
        if (name === "NotSupportedError") return "unsupported";
        if (name === "NotFoundError" || name === "NotReadableError" || name === "OverconstrainedError") return "nocamera";
        return "failed";
    }
}

/** Returns the current camera frame as a stream of JPEG bytes, or null when there is no frame yet. */
export async function capture(video) {
    if (!video?.videoWidth) return null;
    const canvas = document.createElement("canvas");
    canvas.width = video.videoWidth;
    canvas.height = video.videoHeight;
    canvas.getContext("2d").drawImage(video, 0, 0);
    const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", 0.92));
    return blob ?? null;
}

/** Switches the camera off. */
export function stopCamera(video) {
    if (!video) return;
    streams.get(video)?.getTracks().forEach(t => t.stop());
    streams.delete(video);
    video.srcObject = null;
}

/** Stops the recognition engine and frees its memory. */
export async function dispose() {
    const current = engine;
    engine = null;
    if (current) { try { await current.worker.terminate(); } catch { /* already gone */ } }
}
