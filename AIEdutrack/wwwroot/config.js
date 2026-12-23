// Central API configuration for AIEdutrack (Local, GitHub Pages, and Android APK).
// After deploying the backend on Render, replace LIVE_API_BASE with your Render URL (no trailing slash).
(function () {
    const LIVE_API_BASE = "https://YOUR-RENDER-BACKEND.onrender.com";

    const isCapacitor =
        Boolean(
            window.Capacitor &&
            typeof window.Capacitor.isNativePlatform === "function" &&
            window.Capacitor.isNativePlatform()
        ) ||
        window.location.protocol === "capacitor:" ||
        window.location.protocol === "ionic:";

    const host = window.location.hostname;
    const port = window.location.port;
    const isLocalDev =
        !isCapacitor &&
        (host === "localhost" || host === "127.0.0.1") &&
        port !== "";

    window.AIEDUTRACK_API_BASE = isLocalDev
        ? "https://localhost:7116"
        : LIVE_API_BASE;
})();
