// asdamir-theme.js
// Loaded as an ES module:  import("./_content/Asdamir.Web/js/asdamir-theme.js")
//
// What AsdamirThemeProvider needs from the page: the skin and the light/dark mode the host stamped on
// <html> (data-skin / data-bs-theme). The component used to call a global, window.asdGetAttr, that every
// host had to define in its own App.razor; in a host that did not, the component threw on first render.
// The package now brings the read itself and a host needs no script for it.
//
// CSP: a real module file (script-src 'self'); no eval, no inline script.

/** The value of an attribute on the root element, or null when it is not set. */
export function rootAttribute(name) {
    return document.documentElement.getAttribute(name);
}
