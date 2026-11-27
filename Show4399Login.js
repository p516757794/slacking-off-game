(function () {
    "use strict";

    var location = window.location;
    var isLoginPage = location.href === "https://my.4399.com/account/login";
    var isLoginLanding = !location.search && !location.hash &&
        ((location.origin === "https://my.4399.com" && ["/", "/home", "/home/"].indexOf(location.pathname) !== -1) ||
         (location.origin === "https://www.4399.com" && location.pathname === "/"));
    if (!isLoginPage && !isLoginLanding) {
        return "unavailable";
    }

    var login = window.UniLogin;
    if (login && typeof login.getUid === "function" && Number(login.getUid()) > 0) {
        return "signed-in";
    }
    if (isLoginLanding) {
        return "return-home";
    }
    if (!login || typeof login.showPopupLogin !== "function") {
        return "unavailable";
    }

    if (!document.getElementById("loginDiv")) {
        login.showPopupLogin("", "", true);
    }
    if (!document.getElementById("loginDiv")) {
        return "unavailable";
    }

    var style = document.createElement("style");
    style.textContent = [
        "html, body { overflow: hidden !important; }",
        "#loginBg { position: fixed !important; inset: 0 !important;",
        "   width: auto !important; height: auto !important; }",
        "#loginDiv { position: fixed !important; left: 50% !important; top: 50% !important;",
        "   margin: 0 !important; transform-origin: center;",
        "   transform: translate(-50%, -50%) scale(var(--mini-login-fit, 1)); }"
    ].join("\n");
    document.head.appendChild(style);

    var dialog;
    function fitDialog() {
        if (!dialog || !dialog.offsetWidth || !dialog.offsetHeight) {
            return;
        }
        var availableWidth = Math.max(1, window.innerWidth - 16);
        var availableHeight = Math.max(1, window.innerHeight - 16);
        var scale = Math.min(1, availableWidth / dialog.offsetWidth, availableHeight / dialog.offsetHeight);
        dialog.style.setProperty("--mini-login-fit", String(scale));
    }

    var sizeObserver = new ResizeObserver(fitDialog);
    function watchDialog() {
        var nextDialog = document.getElementById("loginDiv");
        if (nextDialog === dialog) {
            return;
        }
        sizeObserver.disconnect();
        dialog = nextDialog;
        if (dialog) {
            sizeObserver.observe(dialog);
            fitDialog();
        }
    }

    // The official widget may replace its dialog when changing login methods.
    new MutationObserver(watchDialog).observe(document.body, { childList: true, subtree: true });
    window.addEventListener("resize", fitDialog);
    watchDialog();
    return window.getComputedStyle(dialog).position === "fixed" ? "ready" : "unavailable";
}());
