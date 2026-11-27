(function () {
    "use strict";

    var gamePage = "https://s1.4399.com/4399swf/upload_swf/ftp10/fanyiss/20130503/2/jifen2.htm";
    var siteOrigin = "https://www.4399.com";
    if (window === window.top || window.parent !== window.top || location.href !== gamePage ||
        !document.referrer || new URL(document.referrer).origin !== siteOrigin) {
        return;
    }

    document.addEventListener("DOMContentLoaded", function () {
        var gameEmbed = document.querySelector("object#flashgame > embed#flashgame1[src='mainload.swf']");
        var helperEmbed = document.querySelector("object#as3info > embed#as3info1[src='as3.swf']");
        if (!gameEmbed || !helperEmbed) {
            return;
        }

        var messages = document.createElement("div");
        messages.setAttribute("role", "status");
        messages.style.cssText = "position:fixed;inset:0;z-index:2;display:grid;place-items:center;" +
            "padding:24px;text-align:center;background:#181513;color:white;font:16px sans-serif;";
        messages.textContent = "\u6b63\u5728\u52a0\u8f7d Flash \u64ad\u653e\u5668\u2026";
        document.body.appendChild(messages);

        var ruffle = document.createElement("script");
        ruffle.src = "https://unpkg.com/@ruffle-rs/ruffle@0.8.0/ruffle.js";
        ruffle.crossOrigin = "anonymous";
        ruffle.integrity = "sha384-QkUl27FYChnBloiwoEpIU1b1xXHyCq62i6CpX0taseumQpWzJjDjQAILMWBUBtTQ";
        window.RufflePlayer = window.RufflePlayer || {};
        window.RufflePlayer.config = { polyfills: false };

        function showError() {
            messages.textContent = "Flash \u6e38\u620f\u52a0\u8f7d\u5931\u8d25\uff0c\u8bf7\u8fd4\u56de\u5217\u8868\u540e\u91cd\u8bd5\u3002";
        }

        function loadMovie(player, embed) {
            // The two original movies use JavaScript callbacks on this 4399 frame.
            return player.ruffle().load({
                url: new URL(embed.getAttribute("src"), gamePage).href,
                base: new URL(".", gamePage).href,
                allowScriptAccess: true,
                openUrlMode: "deny",
                autoplay: "on",
                unmuteOverlay: "hidden",
                splashScreen: false
            });
        }

        ruffle.addEventListener("load", async function () {
            try {
                var source = window.RufflePlayer.newest();
                var gamePlayer = source.createPlayer();
                var helperPlayer = source.createPlayer();
                gamePlayer.id = gameEmbed.id;
                gamePlayer.style.cssText = "position:fixed;inset:0;width:100%;height:100%;display:block;";
                helperPlayer.id = helperEmbed.id;
                helperPlayer.style.cssText = "position:fixed;left:0;top:0;width:1px;height:1px;pointer-events:none;";
                gameEmbed.parentElement.replaceWith(gamePlayer);
                helperEmbed.parentElement.replaceWith(helperPlayer);
                loadMovie(helperPlayer, helperEmbed).catch(function () {});
                await loadMovie(gamePlayer, gameEmbed);
                messages.remove();
            } catch (error) {
                showError();
            }
        });
        ruffle.addEventListener("error", showError);
        document.head.appendChild(ruffle);
    }, { once: true });
}());
