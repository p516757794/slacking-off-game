(function (flashAsset, frameAddress) {
    "use strict";

    if (window === window.top || window.parent !== window.top || location.href !== frameAddress ||
        !document.referrer || new URL(document.referrer).origin !== "https://www.4399.com") {
        return;
    }

    var directFlash = flashAsset !== frameAddress;
    var messages = document.createElement("div");
    messages.setAttribute("role", "status");
    messages.style.cssText = "position:fixed;inset:0;z-index:2;display:grid;place-items:center;" +
        "padding:24px;text-align:center;background:#181513;color:white;font:16px sans-serif;";
    messages.textContent = "\u6b63\u5728\u52a0\u8f7d Flash \u64ad\u653e\u5668\u2026";
    document.body.style.overflow = "hidden";
    document.body.appendChild(messages);

    function showError() {
        messages.textContent = "Flash \u6e38\u620f\u52a0\u8f7d\u5931\u8d25\uff0c\u8bf7\u8fd4\u56de\u5217\u8868\u540e\u91cd\u8bd5\u3002";
    }

    function readMovie(embed) {
        if (!embed) {
            return null;
        }
        var movieUrl = new URL(embed.getAttribute("src"), location.href);
        if (movieUrl.origin !== location.origin || !/^\/4399swf\/upload_swf\/.+\.swf$/i.test(movieUrl.pathname)) {
            return null;
        }
        var movieBase = new URL(".", movieUrl);
        // The standalone player normally swaps this preloader for the movie named by gameswf.
        if (embed.id === "swf1_em" && /\/game1\.htm$/i.test(location.pathname) &&
            /\/gameloader[0-9]*\.swf$/i.test(movieUrl.pathname) && movieBase.href === new URL(".", location.href).href) {
            var gameName = movieUrl.searchParams.get("gameswf");
            if (movieUrl.searchParams.get("isMulti") !== "1" || !gameName || !/^[a-z0-9_-]+\.swf$/i.test(gameName)) {
                return null;
            }
            return { url: new URL(gameName, movieBase).href, base: movieBase.href, allowScriptAccess: false };
        }
        return {
            url: movieUrl.href,
            base: movieBase.href,
            parameters: embed.getAttribute("flashvars") || undefined,
            allowScriptAccess: (embed.getAttribute("allowscriptaccess") || "").toLowerCase() === "always"
        };
    }

    var gameEmbed = document.querySelector("object#flashgame > embed#flashgame1[src], embed#flashgame1[src]");
    var helperEmbed = document.querySelector("object#as3info > embed#as3info1[src]");
    if (!directFlash && !gameEmbed) {
        gameEmbed = Array.from(document.querySelectorAll('embed[type="application/x-shockwave-flash"][src]'))
            .find(function (embed) {
                return embed !== helperEmbed && Number(embed.getAttribute("width")) !== 1 &&
                    Number(embed.getAttribute("height")) !== 1 && readMovie(embed);
            });
    }

    var game = directFlash ? {
        url: flashAsset,
        base: new URL(".", flashAsset).href,
        allowScriptAccess: false
    } : readMovie(gameEmbed);
    var helper = readMovie(helperEmbed);
    if (!game) {
        showError();
        return;
    }

    var ruffle = document.createElement("script");
    ruffle.src = "https://unpkg.com/@ruffle-rs/ruffle@0.8.0/ruffle.js";
    ruffle.crossOrigin = "anonymous";
    ruffle.integrity = "sha384-QkUl27FYChnBloiwoEpIU1b1xXHyCq62i6CpX0taseumQpWzJjDjQAILMWBUBtTQ";
    window.RufflePlayer = window.RufflePlayer || {};
    window.RufflePlayer.config = { polyfills: false };

    function loadMovie(player, movie) {
        return player.ruffle().load(Object.assign({}, movie, {
            openUrlMode: "deny",
            autoplay: "on",
            unmuteOverlay: "hidden",
            splashScreen: false
        }));
    }

    function insertPlayer(embed, player) {
        if (embed) {
            player.id = embed.id;
            (embed.closest("object") || embed).replaceWith(player);
        } else {
            document.body.appendChild(player);
        }
    }

    ruffle.addEventListener("load", async function () {
        try {
            var source = window.RufflePlayer.newest();
            var gamePlayer = source.createPlayer();
            gamePlayer.style.cssText = "position:fixed;inset:0;z-index:1;width:100%;height:100%;display:block;";
            insertPlayer(gameEmbed, gamePlayer);
            if (helper) {
                var helperPlayer = source.createPlayer();
                helperPlayer.style.cssText = "position:fixed;left:0;top:0;width:1px;height:1px;pointer-events:none;";
                insertPlayer(helperEmbed, helperPlayer);
                loadMovie(helperPlayer, helper).catch(function () {});
            }
            await loadMovie(gamePlayer, game);
            messages.remove();
        } catch (error) {
            showError();
        }
    });
    ruffle.addEventListener("error", showError);
    document.head.appendChild(ruffle);
})
