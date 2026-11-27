(function () {
    "use strict";

    var gameUrl = window.location;
    if (window === window.top ||
        !/^https:\/\/(?:sda|szhong|sxiao)\.4399\.com$/.test(gameUrl.origin) ||
        !/^\/4399swf\/upload_swf\/.+\/MINI_GAME_H5_ENTRY_PATTERN$/i.test(gameUrl.pathname)) {
        return;
    }

    var closedButtons = new WeakSet();

    function dismissAd(overlay, closeSelector) {
        overlay.style.setProperty("opacity", "0", "important");
        overlay.style.setProperty("visibility", "hidden", "important");
        overlay.style.setProperty("pointer-events", "none", "important");

        // Use the SDK's close handler only after its own close control appears.
        var button = overlay.querySelector(closeSelector);
        if (button && !closedButtons.has(button)) {
            closedButtons.add(button);
            button.click();
        }
    }

    function hideInterstitials() {
        var sspWindow = document.getElementById("QH_SSP_AD_WINDOW_MAX");
        if (sspWindow) {
            dismissAd(sspWindow, '[class*="index_openWindowAd__"] [class*="index_closeBtn__"]');
        }
        for (var fallback of document.querySelectorAll(".cover.app-mkad, .cover.public-mkad")) {
            var countdown = fallback.querySelector(".mh-countdown");
            // Auto-closing overlays are interstitials. Rewarded ads have a different countdown.
            if (countdown && countdown.textContent.includes("\u81ea\u52a8\u5173\u95ed")) {
                dismissAd(fallback, ".mh-close");
            }
        }
    }

    var observer = new MutationObserver(hideInterstitials);
    observer.observe(document, { childList: true, subtree: true });
    hideInterstitials();
}());
