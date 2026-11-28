// Applies the stored theme (or the operating-system preference) before the first paint to avoid a flash.
(function () {
    var theme = null;
    try { theme = localStorage.getItem("ci-theme"); } catch (e) { /* storage unavailable */ }
    if (theme !== "light" && theme !== "dark") {
        theme = window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark";
    }
    document.documentElement.setAttribute("data-theme", theme);
    // A plugin's theme (extension point ui-contributions): its tokens apply on top of the base theme above. A theme whose plugin is gone has
    // no rule in /plugin-themes.css, so the base theme shows.
    var plugin = null;
    try { plugin = localStorage.getItem("ci-theme-plugin"); } catch (e) { /* storage unavailable */ }
    if (plugin && /^[a-z0-9][a-z0-9.\/-]{0,200}$/.test(plugin)) document.documentElement.setAttribute("data-ci-theme", plugin);
    // Reduced motion (css/motion.css): the reduced versions of the loading animations apply from the first paint (js/motion.js keeps it current).
    if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) document.documentElement.classList.add("ci-rm");
})();
