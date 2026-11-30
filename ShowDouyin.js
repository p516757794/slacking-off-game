(function () {
    "use strict";
    if (window.top !== window || location.origin !== "https://www.douyin.com") {
        return;
    }

    const layout = "data-mini-game-window-douyin";
    const listPage = 'html[' + layout + ']';
    const feedPage = 'html[' + layout + '="feed"]';
    const searchPage = 'html[' + layout + '="search"]';
    const listContainers = listPage + ' :is(body, #root, #douyin-right-container, .parent-route-container, ' +
        '.route-scroll-container, .discover-tab-container, .jingxuanFeedList, .jingxuan-scroll-element, ' +
        '#search-body-container, #search-content-area, #search-content-area > div, #search-result-container)';
    const feedGrid = feedPage + ' .jingxuan-scroll-element > :has(> .discover-video-card-item)';
    const searchGrid = searchPage + ' :is(#search-result-container:has(> [id^="waterfall_item"], > .search-result-card), ' +
        '#search-result-container :is(ul[data-e2e="scroll-list"], :has(> [id^="waterfall_item"])))';

    function updateLayout() {
        const root = document.documentElement;
        const path = location.pathname;
        if (!new URLSearchParams(location.search).has("modal_id")) {
            if (path === "/" || /^\/jingxuan(?:\/|$)/.test(path)) {
                root.setAttribute(layout, "feed");
                return;
            }
            if (/^\/search(?:\/|$)/.test(path)) {
                root.setAttribute(layout, "search");
                return;
            }
        }
        root.removeAttribute(layout);
    }

    function preparePage() {
        const style = document.createElement("style");
        style.textContent = [
            listPage + ' :is(#douyin-navigation, [data-e2e="douyin-navigation"], #douyin-sidebar, .discover-tab-bar, #search-toolbar-container)',
            listPage + ' #douyin-header-container:not(:has(#login-pannel, [role="dialog"], [aria-modal="true"]))',
            listPage + ' #douyin-header:not(:has(#login-pannel, [role="dialog"], [aria-modal="true"]))',
            searchPage + ' #search-content-area > div > :nth-child(2):not(:has(#search-result-container))'
        ].join(",\n") + " { display: none !important; }\n" +

        // The original header is hidden on list pages, so its reserved top space can be removed too.
        listContainers +
            " { min-width: 0 !important; max-width: 100% !important;" +
            " margin-block-start: 0 !important; padding-block-start: 0 !important; }\n" +
        listPage + ' :is(#douyin-right-container, .discover-tab-container, .jingxuanFeedList, .jingxuan-scroll-element, #search-content-area, #search-content-area > div, #search-result-container)' +
            " { width: 100% !important; margin-inline: 0 !important; box-sizing: border-box !important; }\n" +
        listPage + ' #douyin-right-container { flex: 1 1 0% !important; }\n' +

        feedGrid + ",\n" + searchGrid +
            " { display: grid !important; grid-template-columns: repeat(2, minmax(0, 1fr)) !important;" +
            " grid-auto-flow: row !important; gap: 8px !important;" +
            " width: 100% !important; min-width: 0 !important; max-width: 100% !important;" +
            " margin-inline: 0 !important; padding-inline: 8px !important;" +
            " margin-block-start: 0 !important; padding-block-start: 0 !important; box-sizing: border-box !important; }\n" +

        feedGrid + ' > :not(.discover-video-card-item) { grid-column: 1 / -1; }\n' +
        feedGrid + ' > .discover-video-card-item,\n' +
        searchGrid + ' > :is(li, [id^="waterfall_item"]):has(.search-result-card),\n' +
        searchGrid + ' > .search-result-card' +
            " { grid-area: auto !important; min-width: 0 !important; width: auto !important;" +
            " max-width: 100% !important; margin-inline: 0 !important; box-sizing: border-box !important; }\n";
        document.head.appendChild(style);

        updateLayout();
        // Video cards can open and close the player without reloading the document.
        if (window.navigation) {
            window.navigation.addEventListener("currententrychange", updateLayout);
        }
        window.addEventListener("popstate", updateLayout);
        window.addEventListener("pageshow", updateLayout);

        if (document.body && window.chrome && window.chrome.webview) {
            watchAccount();
        }
    }

    function findLoginControl() {
        const controls = document.querySelectorAll(
            '#douyin-header button, #douyin-header [role="button"], #douyin-header a, header button'
        );
        for (const control of controls) {
            const label = (control.getAttribute("aria-label") || control.textContent).trim();
            if (label === "\u767b\u5f55" || label === "\u767b\u5f55\u6296\u97f3" ||
                label === "\u7acb\u5373\u767b\u5f55") {
                return control;
            }
        }
        return null;
    }

    window.miniGameWindowDouyinLogin = function () {
        const control = findLoginControl();
        if (control) {
            control.click();
        }
        return Boolean(control);
    };

    function watchAccount() {
        let lastName;
        let checking = false;
        let attempts = 0;
        let timer;

        function showAccount(name) {
            if (name !== lastName) {
                lastName = name;
                window.chrome.webview.postMessage("douyin-account:" + name);
            }
        }

        function schedule(delay) {
            if (timer === undefined) {
                timer = window.setTimeout(refreshAccount, delay);
            }
        }

        async function refreshAccount() {
            timer = undefined;
            if (findLoginControl()) {
                attempts = 0;
                showAccount("");
                return;
            }
            if (checking || lastName || attempts >= 3 || !document.querySelector("#douyin-header")) {
                return;
            }

            checking = true;
            attempts++;
            try {
                // The browser uses the existing Douyin session for this same-origin profile request.
                const response = await fetch("/aweme/v1/web/user/profile/self/?aid=6383&device_platform=webapp");
                if (response.ok) {
                    const profile = await response.json();
                    const nickname = profile.status_code === 0 && profile.user && profile.user.nickname;
                    if (typeof nickname === "string" && !findLoginControl()) {
                        const cleanName = nickname.replace(/[\u0000-\u001f\u007f]/g, " ").trim();
                        if (cleanName) {
                            showAccount(Array.from(cleanName).slice(0, 100).join(""));
                        }
                    }
                }
            } catch (error) {
                // The regular login and playback stay available when the nickname cannot be read.
            } finally {
                checking = false;
                if (!lastName && attempts > 0 && attempts < 3) {
                    if (timer !== undefined) {
                        window.clearTimeout(timer);
                        timer = undefined;
                    }
                    schedule(1200);
                }
            }
        }

        const observer = new MutationObserver(function () { schedule(250); });
        observer.observe(document.body, { childList: true, subtree: true, characterData: true });
        schedule(250);
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", preparePage, { once: true });
    } else {
        preparePage();
    }
})();
