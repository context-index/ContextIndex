// Small helpers for the interactive UI (no external dependencies; works offline).
window.ciCopyText = async function (text) {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return true;
        }
    } catch (e) { /* fall back below */ }
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    let ok = false;
    try { ok = document.execCommand("copy"); } catch (e) { ok = false; }
    document.body.removeChild(area);
    return ok;
};

window.ciScrollToElement = function (id) {
    const element = document.getElementById(id);
    if (!element) return false;
    element.scrollIntoView({ block: "center" });
    return true;
};

// Dark/light preference of the interactive UI (per browser; null = follow the operating system).
window.ciGetThemePreference = function () {
    try { return localStorage.getItem("ci-theme"); } catch (e) { return null; }
};

window.ciSetThemePreference = function (value) {
    try { localStorage.setItem("ci-theme", value); } catch (e) { /* storage unavailable */ }
};
