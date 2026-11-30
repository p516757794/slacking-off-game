(function (flashAsset, flashFrameAddress) {
    "use strict";

    var playerUrl = new URL(window.location.href);
    if (playerUrl.origin !== "https://www.4399.com" ||
        !/^\/flash\/[1-9][0-9]{0,9}(?:_[1-4])?\.htm$/.test(playerUrl.pathname)) {
        return false;
    }

    var gameBox = document.querySelector("#bigdiv #middlediv #gamebox");
    var game = gameBox && gameBox.querySelector("#swfdiv #game");
    var directFlash = flashAsset && flashFrameAddress !== flashAsset;
    var standaloneFrame = !game && flashAsset && !directFlash && /\/game1\.htm$/i.test(flashAsset) &&
        document.querySelector("#swfdiv > iframe#flash22");
    if (standaloneFrame) {
        gameBox = standaloneFrame.parentElement;
    }
    if (!game && !standaloneFrame) {
        return false;
    }

    var surface = standaloneFrame ||
        (directFlash ? game.querySelector("object#flashgame") : game.querySelector("iframe#flash22"));
    if (!surface) {
        return false;
    }

    var source = directFlash ? surface.querySelector("embed#flashgame1") : surface;
    var sourceUrl = source && source.getAttribute("src");
    if (!sourceUrl) {
        return false;
    }

    var gameUrl = new URL(sourceUrl, playerUrl);
    var width = Number(surface.getAttribute("width"));
    var height = Number(surface.getAttribute("height"));
    var isH5Frame = /^https:\/\/MINI_GAME_H5_SERVER_PATTERN$/.test(gameUrl.origin) &&
        /^\/4399swf\/upload_swf\/.+\/MINI_GAME_H5_ENTRY_PATTERN$/i.test(gameUrl.pathname) &&
        (Number(window.isHTML5) === 1 ||
            (gameUrl.hostname !== "s1.4399.com" && /\/index\.html?$/i.test(gameUrl.pathname)));
    if ((flashAsset ? gameUrl.href !== flashAsset : !isH5Frame) ||
        !Number.isInteger(width) || width <= 0 || !Number.isInteger(height) || height <= 0) {
        return false;
    }

    if (directFlash) {
        var frame = document.createElement("iframe");
        frame.id = "flash22";
        frame.title = "Flash";
        frame.referrerPolicy = "origin";
        frame.src = flashFrameAddress;
        surface.replaceWith(frame);
    }

    if (standaloneFrame) {
        gameBox.classList.add("mini-game-standalone");
    }
    gameBox.style.setProperty("--mini-game-width", width + "px");
    gameBox.style.setProperty("--mini-game-height", height + "px");

    var style = document.createElement("style");
    style.textContent = [
        "html, body { overflow: hidden !important; background: #181513 !important; }",
        "#bigdiv, #middlediv { position: static !important; z-index: auto !important; }",
        "#mini-game-matte { position: fixed; inset: 0; background: #181513; z-index: 100000; }",
        "#gamebox, #swfdiv.mini-game-standalone { position: fixed !important; left: 50% !important; top: 50% !important;",
        "   width: var(--mini-game-width) !important; height: var(--mini-game-height) !important;",
        "   margin: 0 !important; padding: 0 !important;",
        "   transform: translate(-50%, -50%) scale(var(--mini-game-fit));",
        "   overflow: hidden !important; background: #181513 !important; z-index: 100001 !important; }",
        "#gamebox #swfdiv, #gamebox #game { position: absolute !important; inset: 0 !important;",
        "   width: 100% !important; height: 100% !important; margin: 0 !important; padding: 0 !important; }",
        "#gamebox #swfdiv { z-index: 0 !important; }",
        "#gamebox #flash22, #swfdiv.mini-game-standalone > #flash22 { display: block; width: 100% !important;",
        "   height: 100% !important; border: 0; }",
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
})
