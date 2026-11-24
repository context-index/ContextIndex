// Applies the stored theme (or the operating-system preference) before the first paint to avoid a flash.
(function () {
    var theme = null;
    try { theme = localStorage.getItem("ci-theme"); } catch (e) { /* storage unavailable */ }
    if (theme !== "light" && theme !== "dark") {
        theme = window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark";
    }
    document.documentElement.setAttribute("data-theme", theme);
    // Reduced motion (css/motion.css): the reduced versions of the loading animations apply from the first paint (js/motion.js keeps it current).
    if (window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches) document.documentElement.classList.add("ci-rm");
})();
