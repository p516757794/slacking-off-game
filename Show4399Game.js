(function () {
    "use strict";

    var playerUrl = new URL(window.location.href);
    var gameBox = document.querySelector("#bigdiv #middlediv #gamebox");
    var gameFrame = gameBox && gameBox.querySelector("#swfdiv #game iframe#flash22");
    if (playerUrl.origin !== "https://www.4399.com" ||
        !/^\/flash\/[1-9][0-9]{0,9}(?:_[1-4])?\.htm$/.test(playerUrl.pathname) ||
        !gameFrame || !gameFrame.getAttribute("src")) {
        return false;
    }

    var gameUrl = new URL(gameFrame.src);
    var width = Number(gameFrame.getAttribute("width"));
    var height = Number(gameFrame.getAttribute("height"));
    var isH5Frame = /^https:\/\/(?:sda|szhong|sxiao)\.4399\.com$/.test(gameUrl.origin) &&
        /^\/4399swf\/upload_swf\/.+\/index\.html?$/.test(gameUrl.pathname);
    var isFishingFrame = playerUrl.href === "https://www.4399.com/flash/62436.htm" &&
        gameUrl.href === "https://s1.4399.com/4399swf/upload_swf/ftp10/fanyiss/20130503/2/jifen2.htm";
    if ((!isH5Frame && !isFishingFrame) ||
        !Number.isInteger(width) || width <= 0 || !Number.isInteger(height) || height <= 0) {
        return false;
    }

    gameBox.style.setProperty("--mini-game-width", width + "px");
    gameBox.style.setProperty("--mini-game-height", height + "px");

    var style = document.createElement("style");
    style.textContent = [
        "html, body { overflow: hidden !important; background: #181513 !important; }",
        "#bigdiv, #middlediv { position: static !important; z-index: auto !important; }",
        "#mini-game-matte { position: fixed; inset: 0; background: #181513; z-index: 100000; }",
        "#gamebox { position: fixed !important; left: 50% !important; top: 50% !important;",
        "   width: var(--mini-game-width) !important; height: var(--mini-game-height) !important;",
        "   margin: 0 !important; padding: 0 !important;",
        "   transform: translate(-50%, -50%) scale(var(--mini-game-fit));",
        "   overflow: hidden !important; background: #181513 !important; z-index: 100001 !important; }",
        "#gamebox #swfdiv, #gamebox #game { position: absolute !important; inset: 0 !important;",
        "   width: 100% !important; height: 100% !important; margin: 0 !important; padding: 0 !important; }",
        "#gamebox #swfdiv { z-index: 0 !important; }",
        "#gamebox #flash22 { display: block; width: 100% !important; height: 100% !important; border: 0; }",
        // The 4399 loading-page promotions are rendered in this overlay.
        "#gamebox #addiv:has(> iframe[src='/loadimg/loading.htm']) { display: none !important; }",
        "#Anti_mask, .ucenter_dialog_mask, #loginMask, #loginBg { z-index: 100002 !important; }",
        "#Anti_open, #loginDiv, .ucenter_dialog { z-index: 100003 !important; }"
    ].join("\n");

    function fitGame() {
        var scale = Math.min(window.innerWidth / width, window.innerHeight / height);
        gameBox.style.setProperty("--mini-game-fit", String(scale));
    }

    var matte = document.createElement("div");
    matte.id = "mini-game-matte";
    matte.setAttribute("aria-hidden", "true");
    fitGame();
    document.head.appendChild(style);
    document.body.appendChild(matte);
    window.addEventListener("resize", fitGame);

    return window.getComputedStyle(gameBox).position === "fixed" &&
        window.getComputedStyle(matte).position === "fixed";
}());
