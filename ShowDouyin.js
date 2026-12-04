(function () {
    "use strict";
    let waitingForInput = document.hidden, coverOnly = false;
    window.miniGameWindowPauseMedia = function () {
        waitingForInput = true;
        document.querySelectorAll("video, audio").forEach(media => media.pause());
    };
    document.addEventListener("visibilitychange", function () {
        if (document.hidden) window.miniGameWindowPauseMedia();
    });
    document.addEventListener("play", function (event) {
        if ((document.hidden || waitingForInput || coverOnly) && event.target instanceof HTMLMediaElement)
            event.target.pause();
    }, true);
    function allowPlayback(event) {
        if (event.isTrusted && !document.hidden) waitingForInput = false;
    }
    document.addEventListener("pointerdown", allowPlayback, true);
    document.addEventListener("keydown", function (event) {
        if (event.key === " " || event.key === "Enter" || event.key === "MediaPlayPause")
            allowPlayback(event);
    }, true);

    // Media can live in a child frame. Only the top-level feed needs layout changes.
    if (window.top !== window || location.origin !== "https://www.douyin.com") {
        return;
    }
    function bindCardWheel(isActive, step) {
        let sum = 0, last = 0, latched = false, direction = 0;
        window.addEventListener("wheel", event => {
            if (!event.isTrusted || !isActive() || event.ctrlKey || !event.deltaY ||
                Math.abs(event.deltaX) > Math.abs(event.deltaY)) return;
            event.preventDefault();
            event.stopImmediatePropagation();
            const now = performance.now(), sign = Math.sign(event.deltaY);
            if (now - last > 160 || direction !== sign) { sum = 0; latched = false; }
            direction = sign;
            last = now;
            // A mouse detent is discrete. A precision touchpad may send dozens of smaller events.
            const detent = event.wheelDeltaY && Math.abs(event.wheelDeltaY) % 120 === 0;
            if (event.deltaMode !== 0 || detent || (Number.isInteger(event.deltaY) &&
                (Math.abs(event.deltaY) === 100 || Math.abs(event.deltaY) === 120))) {
                sum = 0;
                step(sign);
            } else if (!latched) {
                sum += Math.abs(event.deltaY);
                if (sum >= 32) { latched = true; step(sign); }
            }
        }, { capture: true, passive: false });
    }

    function visibleDialog() {
        return Array.from(document.querySelectorAll('dialog[open], [aria-modal="true"], #login-pannel, [id*="captcha"]'))
            .some(node => {
                const box = node.getBoundingClientRect(), style = getComputedStyle(node);
                const playerDialog = node.matches('dialog,[aria-modal="true"]') && node.querySelector("video") &&
                    !node.querySelector('input[type="password"],input[autocomplete="one-time-code"],[id*="captcha"],#login-pannel');
                return !playerDialog && box.width > 1 && box.height > 1 && style.visibility !== "hidden" && style.opacity !== "0";
            });
    }

    const cardText = { idle:"\u70b9\u51fb\u64ad\u653e", loading:"\u52a0\u8f7d\u4e2d", paused:"\u5df2\u6682\u505c", ended:"\u64ad\u653e\u5b8c\u6bd5" };
    const badgeStyle = '.state{display:inline-flex;align-items:center;gap:5px;max-width:85%;box-sizing:border-box;' +
        'padding:4px 8px;border-radius:12px;background:#171717b8;color:white;font:12px/1.3 system-ui;pointer-events:none}' +
        '.state:empty{display:none}.state[data-state=loading]::before{content:"";width:11px;height:11px;' +
        'box-sizing:border-box;border:2px solid #ffffff60;border-top-color:white;border-radius:50%;animation:mini-spin .8s linear infinite}' +
        '@keyframes mini-spin{to{transform:rotate(360deg)}}@media(prefers-reduced-motion:reduce){.state::before{animation:none!important}}';
    function showCardBadge(label, state, text) {
        if (label.dataset.state !== state) label.dataset.state = state;
        if (label.textContent !== text) label.textContent = text;
    }

    function attachCardControls(video, togglePlayback, explicitlyPaused, mediaFailed) {
        const host = document.createElement("div");
        host.setAttribute("data-mini-card-controls", "");
        // Keep the compact controls above the site player without moving its video element.
        host.style.cssText = "all:initial!important;position:fixed!important;inset:auto 32px 3px 5px!important;" +
            "height:34px!important;width:auto!important;max-width:none!important;max-height:none!important;" +
            "margin:0!important;padding:0!important;border:0!important;overflow:visible!important;" +
            "background:transparent!important;box-shadow:none!important;pointer-events:none!important;z-index:2147483647!important;";
        const shadow = host.attachShadow({mode:"closed"});
        shadow.innerHTML = '<style>' + badgeStyle +
            '.state{position:fixed;left:50%;top:50%;transform:translate(-50%,-50%)}' +
            '.bar{height:100%;display:flex;align-items:center;gap:7px;direction:ltr;color:white;visibility:hidden}' +
            ':host-context(html[data-mini-card-hover]) .bar{visibility:visible}' +
            'button,input{box-sizing:border-box;pointer-events:auto;margin:0;cursor:pointer}' +
            'button{display:grid;place-items:center;width:32px;height:32px;border-radius:50%;padding:0;border:1px solid #ffffff80;' +
            'background:#151515ad;color:white;flex:none}button::before{content:"";width:10px;height:14px;box-sizing:border-box;' +
            'border-left:3px solid;border-right:3px solid}button[data-play]::before{width:0;height:0;margin-left:2px;' +
            'border:solid transparent;border-width:7px 0 7px 11px;border-left-color:currentColor}' +
            'input{-webkit-appearance:none;appearance:none;flex:1;min-width:0;height:26px;background:transparent;padding:0}' +
            'input::-webkit-slider-runnable-track{height:5px;border-radius:6px;box-shadow:0 0 0 1px #3339;' +
            'background:linear-gradient(to right,white var(--filled,0%),#555b var(--filled,0%))}' +
            'input::-webkit-slider-thumb{-webkit-appearance:none;width:13px;height:13px;margin-top:-4px;' +
            'border-radius:50%;background:white;box-shadow:0 0 2px #111}input:disabled{opacity:.55;cursor:default}' +
            'button:focus-visible,input:focus-visible{outline:2px solid white;outline-offset:1px}</style>' +
            '<span class="state" role="status" aria-live="polite" aria-atomic="true"></span>' +
            '<div class="bar"><button type="button"></button><input type="range" min="0" step="0.1" value="0" aria-label="\u64ad\u653e\u8fdb\u5ea6"></div>';
        const button = shadow.querySelector("button");
        const slider = shadow.querySelector("input");
        const badge = shadow.querySelector(".state");
        let dragging = false, started = !video.paused && video.currentTime > 0 && video.readyState >= 3;
        let lastTime = video.currentTime;
        function state(name) { showCardBadge(badge, name, cardText[name] || ""); }
        function mediaState(event) {
            const type = event.type;
            if (video.error) { mediaFailed(); return; }
            if (video.ended) { state("ended"); return; }
            if (explicitlyPaused()) { state("paused"); return; }
            if (type === "playing" || (type === "timeupdate" && !video.paused && !video.seeking &&
                video.readyState >= 3 && video.currentTime > lastTime)) {
                started = true;
                state("");
            } else if (type === "pause" && started) {
                state("paused");
            } else if (type === "play" || type === "loadstart" || type === "emptied" ||
                (!video.paused && (type === "waiting" || type === "seeking" ||
                (type === "stalled" && video.readyState < 3)))) {
                state("loading");
            }
            lastTime = video.currentTime;
        }
        const stateEvents = ["playing","play","pause","waiting","stalled","seeking","timeupdate","ended","error","loadstart","emptied"];
        stateEvents.forEach(type => video.addEventListener(type, mediaState));
        state(explicitlyPaused() ? "paused" : started ? "" : "loading");
        function timeLabel(seconds) {
            const whole = Math.floor(seconds);
            return Math.floor(whole / 60) + ":" + String(whole % 60).padStart(2, "0");
        }
        function update() {
            const paused = video.paused || video.ended;
            button.toggleAttribute("data-play", paused);
            button.title = paused ? "\u64ad\u653e" : "\u6682\u505c";
            button.setAttribute("aria-label", button.title);
            const length = video.duration;
            const canSeek = Number.isFinite(length) && length > 0;
            slider.disabled = !canSeek;
            slider.max = canSeek ? length : 0;
            if (!dragging || !canSeek)
                slider.value = canSeek ? Math.max(0, Math.min(video.currentTime || 0, length)) : 0;
            const position = slider.valueAsNumber || 0;
            slider.style.setProperty("--filled", (canSeek ? position * 100 / length : 0) + "%");
            slider.setAttribute("aria-valuetext", canSeek ? timeLabel(position) + " / " + timeLabel(length) : "\u6682\u65e0\u65f6\u957f");
        }
        button.addEventListener("click", e => { if (e.isTrusted) togglePlayback(e); });
        slider.addEventListener("pointerdown", e => {
            if (!e.isPrimary || e.button !== 0) return;
            dragging = true;
            slider.setPointerCapture(e.pointerId);
        });
        function finishDrag() { dragging = false; update(); }
        slider.addEventListener("lostpointercapture", finishDrag);
        slider.addEventListener("blur", finishDrag);
        slider.addEventListener("input", () => {
            if (!slider.disabled && Number.isFinite(video.duration))
                video.currentTime = Math.min(slider.valueAsNumber, video.duration);
            update();
        });
        ["click", "pointerdown", "pointerup", "keydown", "keyup"].forEach(type =>
            shadow.addEventListener(type, e => e.stopPropagation()));
        const events = ["play", "pause", "ended", "loadedmetadata", "durationchange", "timeupdate", "seeked", "emptied"];
        events.forEach(type => video.addEventListener(type, update));
        document.documentElement.appendChild(host);
        if (typeof host.showPopover === "function") {
            host.setAttribute("popover", "manual");
            try { host.showPopover(); } catch (_) { host.removeAttribute("popover"); }
        }
        update();
        return { state, remove() {
            stateEvents.forEach(type => video.removeEventListener(type, mediaState));
            events.forEach(type => video.removeEventListener(type, update));
            host.remove();
        } };
    }

    // The official video page runs in a second view, sharing the user's normal Douyin session.
    function isDetail() {
        return /^\/(?:video|note)\//.test(location.pathname) || new URLSearchParams(location.search).has("modal_id");
    }

    // Claim the site's mini-player action before its handler can close the current video.
    function isPipAction(event) {
        if (!isDetail() && !window.miniDouyinCardPlayer && !document.querySelector("video")) return false;
        for (const node of event.composedPath()) {
            if (!(node instanceof Element)) continue;
            if (node.matches('xg-player,xg-controls,.xgplayer-controls,body,html')) break;
            const attrs = ["class","id","data-e2e","data-testid","data-action","data-plugin","aria-label","title",
                "data-tip","data-tooltip","data-title","href","xlink:href"].map(key => node.getAttribute(key) || "").join(" ");
            if (/(?:^|[\s#_-])(?:pip|picture[-_ ]?in[-_ ]?picture|mini[-_ ]?(?:screen|player))(?:$|[\s_-])/i.test(attrs) ||
                /\u753b\u4e2d\u753b|\u5c0f\u7a97(?:\u53e3)?\u64ad\u653e|\u5c0f\u7a97\u6a21\u5f0f/.test(attrs)) return true;
            if (node.matches('button,[role=button],xg-icon,[tabindex]')) {
                const text = (node.textContent || "").trim();
                if (text.length <= 40 && /\u753b\u4e2d\u753b|\u5c0f\u7a97(?:\u53e3)?\u64ad\u653e|\u5c0f\u7a97\u6a21\u5f0f/.test(text)) return true;
                break;
            }
        }
        return false;
    }
    let inlineVideo, inlineUrl, refreshInlinePlayback, previewChanged, ownedCardId = "";
    function routeVideoId(url = new URL(location.href)) {
        return url.searchParams.get("modal_id") ||
            (url.pathname.match(/^\/(?:video|note)\/(\d{6,22})\/?$/) || [])[1] || "";
    }
    function ownsCard() {
        const path = location.pathname.replace(/\/$/, "");
        return !!ownedCardId && routeVideoId() === ownedCardId &&
            (path === "/video/" + ownedCardId || path === "/note/" + ownedCardId);
    }
    function hasListPreview() {
        return !window.miniDouyinCardPlayer && !isDetail() && inlineUrl === location.href &&
            !!inlineVideo && inlineVideo.isConnected;
    }
    function keepInline(event) {
        if (!event.isTrusted || event.button > 0 ||
            (event.type.startsWith("key") && event.key !== "Enter" && event.key !== " ") || !isPipAction(event)) return;
        let video;
        for (const node of event.composedPath()) {
            if (!(node instanceof Element)) continue;
            if (node.matches('body,html,main,#root,#douyin-right-container')) break;
            const videos = node.getElementsByTagName("video");
            if (videos.length > 1) break;
            if (videos.length === 1) { video = videos[0]; break; }
        }
        if (!video && isDetail()) video = document.querySelector("video[data-mini-clean-video]");
        if (!video || (window.miniDouyinCardPlayer && !ownsCard())) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        if (event.type === "click" || event.type === "keydown") {
            inlineVideo = video;
            inlineUrl = location.href;
            if (refreshInlinePlayback) refreshInlinePlayback();
        }
    }
    for (const type of ["pointerdown","pointerup","mousedown","mouseup","click","dblclick","keydown","keyup"])
        window.addEventListener(type, keepInline, true);

    function installPlaybackSurface() {
        const root = document.documentElement;
        const transport = 'xg-controls,.xgplayer-controls,[data-e2e="video-player-controls"]';
        const details = '[data-e2e="video-desc"],[data-e2e="video-author"],[data-e2e="browse-video-desc"],' +
            '[data-e2e="feed-video-desc"],[data-e2e="feed-video-nickname"],[data-e2e="video-info"],' +
            '[data-e2e="detail-video-info"],[data-e2e="video-info-detail"],[data-e2e="detail-video-desc"],' +
            '[data-e2e="browse-video-nickname"],a[href^="/user/"]';
        const actions = '[data-e2e="video-player-sidebar"],[data-e2e="video-player-right"],[data-e2e="video-toolbar"],' +
            '[data-e2e="video-avatar"],[data-e2e="video-like"],[data-e2e="video-digg"],[data-e2e="video-comment"],' +
            '[data-e2e="video-collect"],[data-e2e="video-share"],[data-e2e="feed-video-digg"],' +
            '[data-e2e="feed-video-comment"],[data-e2e="feed-video-collect"],[data-e2e="feed-video-share"],' +
            '[aria-label^="\u70b9\u8d5e"],[aria-label^="\u8bc4\u8bba"],[aria-label^="\u6536\u85cf"],[aria-label^="\u5206\u4eab"]';
        const active = 'html[data-mini-playback]';
        const frame = active + ' [data-mini-player-frame]';
        const hovered = active + '[data-mini-card-hover] [data-mini-player-frame] ';
        const overlay = ':is(' + (window.miniDouyinCardPlayer ? [details, actions] : [transport, details, actions]).join(',') + ')';
        const dialog = ':is(dialog[open],[aria-modal="true"],#login-pannel,[id*="captcha"])';
        const style = document.createElement("style");
        style.textContent = [
            active + ',' + active + ' body{overflow:hidden!important}',
            active + ' [data-mini-clean-parent]{transform:none!important;translate:none!important;rotate:none!important;scale:none!important;' +
                'filter:none!important;backdrop-filter:none!important;perspective:none!important;' +
                'contain:none!important;container-type:normal!important;will-change:auto!important;clip-path:none!important;' +
                'overflow:visible!important;opacity:1!important;z-index:2147483646!important}',
            frame + ' [data-mini-clean-parent]{z-index:auto!important}',
            frame + '[data-mini-player-frame]{position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;' +
                'min-width:0!important;min-height:0!important;max-width:none!important;max-height:none!important;box-sizing:border-box!important;' +
                'margin:0!important;padding:0!important;border:0!important;border-radius:0!important;background:#000!important;' +
                'visibility:visible!important;overflow:hidden!important;isolation:isolate!important;z-index:2147483646!important}',
            // Leave dialog roots and their ancestors measurable so login/verification can take over.
            frame + ' :where(*):not(:where(' + dialog + ',:has(' + dialog + '))){visibility:hidden!important}',
            active + ' video[data-mini-clean-video]{visibility:visible!important;display:block!important;position:fixed!important;' +
                'inset:0!important;margin:0!important;width:100vw!important;height:100vh!important;max-width:none!important;max-height:none!important;' +
                'transform:none!important;object-fit:contain!important;background:#000!important;z-index:-1!important}',
            active + ' video[data-mini-card-video],' + active + '[data-mini-inline-card] video[data-mini-clean-video]{object-fit:cover!important}',
            active + ':not([data-mini-card-hover]) video[data-mini-clean-video]::-webkit-media-controls{display:none!important}',
            hovered + overlay + ',' + hovered + overlay + ' *{visibility:visible!important}',
            hovered + overlay + '{opacity:1!important;pointer-events:auto!important}',
            hovered + ':is(' + transport + '){position:fixed!important;inset:auto 0 0!important;width:100%!important;' +
                'transform:none!important;z-index:2!important}',
            window.miniDouyinCardPlayer ? frame + ' :is(' + transport + '),' +
                active + ' video[data-mini-card-video]::-webkit-media-controls{display:none!important}' : '',
            active + '[data-mini-card-hover] [data-mini-regular-status]{display:none!important}'
        ].join("\n");
        document.head.appendChild(style);
        let selected, parents = [], shell, status, label, timer;
        const events = ["playing","play","pause","ended","waiting","stalled","seeked","seeking","timeupdate","error","loadstart","loadeddata"];
        let buffering = false, errorTimer, confirmedError = false, started = false, wantsPlayback = false;
        let retriedResource;
        function updateStatus(event) {
            if (!selected || !label) return;
            if (event && (event.type === "playing" || event.type === "play")) wantsPlayback = true;
            if (event && event.type === "pause" && !selected.error) wantsPlayback = false;
            if (event && event.type === "playing") started = true;
            if (selected.error) {
                if (!confirmedError && errorTimer === undefined) {
                    const video = selected, resource = video.currentSrc, page = location.href;
                    errorTimer = setTimeout(() => {
                        errorTimer = undefined;
                        if (video !== selected || !video.isConnected || page !== location.href || !video.error ||
                            document.hidden || visibleDialog() || coverOnly) return;
                        const key = page + "|" + resource;
                        if (video.error.code === 2 && !started && !video.currentTime && wantsPlayback && !waitingForInput &&
                            /^https?:/.test(resource) && resource === video.currentSrc && retriedResource !== key) {
                            retriedResource = key;
                            video.load();
                            video.play().catch(() => { if (video === selected) updateStatus(); });
                        } else {
                            confirmedError = true;
                            updateStatus();
                        }
                    }, 1800);
                }
                showCardBadge(label, confirmedError ? "" : "loading", confirmedError ? "\u52a0\u8f7d\u5931\u8d25" : cardText.loading);
                return;
            }
            clearTimeout(errorTimer);
            errorTimer = undefined;
            confirmedError = false;
            if (event && (event.type === "waiting" || event.type === "seeking" || event.type === "play")) buffering = true;
            if (event && (event.type === "playing" || (event.type === "timeupdate" && selected.readyState >= 3 && !selected.seeking))) buffering = false;
            const name = selected.ended ? "ended" : selected.paused ? "paused" :
                buffering || selected.readyState < 3 ? "loading" : "";
            showCardBadge(label, name, cardText[name] || "");
        }
        // A post may place its author and action buttons beside (rather than inside) xg-player.
        // Stop at the surrounding feed or another video, even when both use the same markup.
        function playerFrame(video) {
            const player = video.closest('xg-player,.xgplayer,[data-e2e="video-player"]');
            let frame = player || (video.parentElement === document.body ? video : video.parentElement);
            let best = 0;
            for (let p = frame; p && p !== document.body; p = p.parentElement) {
                if (p.matches('main,#root,#douyin-right-container,.jingxuanFeedList,.jingxuan-scroll-element,#search-result-container')) break;
                if (p.querySelector('nav,.discover-video-card-item,.search-result-card,[id^="waterfall_item"]') ||
                    p.querySelectorAll("video").length > 1) break;
                const score = Number(!!p.querySelector(details)) + Number(!!p.querySelector(actions));
                if (score > best) { frame = p; best = score; }
                if (best === 2 || p.matches('[data-e2e="feed-active-video"],[data-e2e="feed-video"],[data-e2e="feed-item"]')) break;
            }
            return frame;
        }
        let nativeControlsAdded = false;
        function updateFrame(video) {
            const next = playerFrame(video);
            if (next !== shell) {
                if (shell) shell.removeAttribute("data-mini-player-frame");
                shell = next;
                shell.setAttribute("data-mini-player-frame", "");
            }
            // Preserve the same media element if the site moves it into its inline player.
            const lineage = [];
            for (let p = video.parentElement; p && p !== document.body; p = p.parentElement) lineage.push(p);
            if (lineage.length !== parents.length || lineage.some((p, i) => parents[i] !== p)) {
                parents.forEach(p => p.removeAttribute("data-mini-clean-parent"));
                parents = lineage;
                parents.forEach(p => p.setAttribute("data-mini-clean-parent", ""));
            }
            if (!window.miniDouyinCardPlayer) {
                if (shell.querySelector(transport)) {
                    if (nativeControlsAdded) { video.controls = false; nativeControlsAdded = false; }
                } else if (!video.controls) {
                    video.controls = true;
                    nativeControlsAdded = true;
                }
            }
        }
        function select(video) {
            if (selected === video) {
                if (video) updateFrame(video);
                return;
            }
            if (selected) {
                selected.removeAttribute("data-mini-clean-video");
                if (nativeControlsAdded) { selected.controls = false; nativeControlsAdded = false; }
                events.forEach(type => selected.removeEventListener(type, updateStatus));
            }
            parents.forEach(node => node.removeAttribute("data-mini-clean-parent"));
            if (shell) shell.removeAttribute("data-mini-player-frame");
            if (status) status.remove();
            clearTimeout(errorTimer);
            errorTimer = undefined;
            confirmedError = false;
            started = !!video && video.currentTime > 0;
            wantsPlayback = !!video && !video.paused;
            selected = video; parents = []; shell = status = label = null; buffering = false;
            if (!video) return;
            video.setAttribute("data-mini-clean-video", "");
            updateFrame(video);
            if (!window.miniDouyinCardPlayer) {
                status = document.createElement("div");
                status.setAttribute("data-mini-regular-status","");
                status.style.cssText = "position:fixed!important;left:50%!important;top:50%!important;transform:translate(-50%,-50%)!important;pointer-events:none!important;z-index:2147483647!important";
                const shadow = status.attachShadow({mode:"closed"});
                shadow.innerHTML = '<style>' + badgeStyle + '</style><span class="state" role="status"></span>';
                label = shadow.querySelector("span");
                document.documentElement.appendChild(status);
                events.forEach(type => video.addEventListener(type, updateStatus));
                updateStatus();
            }
        }
        let playbackUrl, previewOpen;
        function refresh() {
            timer = undefined;
            // A real navigation can select a different post; hovering has no effect on its identity.
            if (playbackUrl !== location.href) {
                root.removeAttribute("data-mini-playback");
                select(null);
                playbackUrl = location.href;
            }
            if (inlineVideo && (inlineUrl !== location.href || !inlineVideo.isConnected)) inlineVideo = null;
            const preview = hasListPreview();
            if (!window.miniDouyinCardPlayer && preview !== previewOpen) {
                previewOpen = preview;
                window.chrome.webview.postMessage(preview ? "mini-douyin:preview-open" : "mini-douyin:preview-closed");
                if (previewChanged) previewChanged();
            }
            let video = null;
            if (!coverOnly && (window.miniDouyinCardPlayer ? ownsCard() : isDetail() || preview) && !visibleDialog()) {
                video = document.querySelector("video[data-mini-card-video]") || inlineVideo;
                if (!video) {
                    const candidates = Array.from(document.querySelectorAll('dialog[open] video,[aria-modal="true"] video,[data-e2e="feed-active-video"] video'));
                    if (selected) candidates.push(selected);
                    const visible = candidates.filter(v => v.isConnected && v.getClientRects().length);
                    video = visible.find(v => !v.error) || visible[0];
                }
                if (!video) {
                    let best = 0;
                    for (const v of document.querySelectorAll("video")) {
                        const r = v.getBoundingClientRect();
                        const area = Math.max(0, Math.min(innerWidth,r.right)-Math.max(0,r.left)) *
                            Math.max(0, Math.min(innerHeight,r.bottom)-Math.max(0,r.top));
                        const score = area * (v.paused ? 1 : 2);
                        if (score > best) { best = score; video = v; }
                    }
                }
            }
            select(video);
            root.toggleAttribute("data-mini-playback", !!video);
        }
        function queue() { if (timer === undefined) timer = setTimeout(refresh, 50); }
        refreshInlinePlayback = queue;
        window.chrome.webview.addEventListener("message", e => {
            if (e.data === "mini-douyin:close-preview" && hasListPreview()) {
                inlineVideo = null;
                refresh();
                return;
            }
            if (e.data !== "mini-card:pointer-in" && e.data !== "mini-card:pointer-out") return;
            // Hover only reveals controls. It must never pick a new video or expose the feed.
            root.toggleAttribute("data-mini-card-hover", e.data === "mini-card:pointer-in");
        });
        new MutationObserver(queue).observe(document.body, {subtree:true, childList:true});
        document.addEventListener("playing", queue, true);
        window.addEventListener("popstate", queue);
        if (window.navigation) window.navigation.addEventListener("currententrychange", queue);
        refresh();
    }

    function prepareCardPlayer() {
        const bridge = window.chrome.webview;
        let selected, controls, ready = false, fallbackMuted = false, pausedByUser = false, pausedByHost = false;
        let playAttempt = 0, waitingBadge, lastRoute = location.href, intentId = "";
        let failureTimer, failureSent = false, advanced = false;
        if (routeVideoId()) waitingForInput = true;
        bridge.addEventListener("message", e => {
            if (document.documentElement && (e.data === "mini-card:pointer-in" || e.data === "mini-card:pointer-out"))
                document.documentElement.toggleAttribute("data-mini-card-hover", e.data === "mini-card:pointer-in");
            if (typeof e.data === "string" && e.data.startsWith("mini-card:owner:")) {
                const id = e.data.slice("mini-card:owner:".length);
                if (!/^\d{6,22}$/.test(id) || id !== routeVideoId()) return;
                if (intentId !== id) { pausedByUser = advanced = false; intentId = id; }
                ownedCardId = id;
                if (refreshInlinePlayback) refreshInlinePlayback();
                findVideo();
                return;
            }
            if (!ownsCard()) return;
            if (e.data === "mini-card:pause") {
                pausedByHost = true;
                window.miniGameWindowPauseMedia();
                if (controls) controls.state("paused");
            }
            if (e.data === "mini-card:autoplay" && !document.hidden) {
                pausedByHost = false;
                waitingForInput = false;
                if (selected) play(selected);
            }
        });
        function checkAutoplay() {
            if (routeVideoId()) bridge.postMessage("mini-card:can-play?");
        }
        function routeChanged() {
            if (lastRoute === location.href) return;
            lastRoute = location.href;
            if (!ownsCard()) {
                ownedCardId = "";
                ready = false;
                clearWaitingBadge();
                releaseVideo();
            }
            if (refreshInlinePlayback) refreshInlinePlayback();
            checkAutoplay();
        }
        window.addEventListener("popstate", routeChanged);
        if (window.navigation) window.navigation.addEventListener("currententrychange", routeChanged);
        document.addEventListener("visibilitychange", () => { if (!document.hidden) checkAutoplay(); });
        function notifyReady() {
            if (!ready) { ready = true; bridge.postMessage("mini-card:ready"); }
        }
        // Scrolling belongs to the selected work even while its media element is being replaced.
        bindCardWheel(() => ownsCard() && !visibleDialog(), sign => bridge.postMessage(sign > 0 ? "mini-card:next" : "mini-card:previous"));
        function reportIfStillFailed(video) {
            if (video !== selected || failureTimer !== undefined || failureSent || !ownsCard() ||
                document.hidden || waitingForInput || pausedByUser || pausedByHost) return;
            const position = video.currentTime, resource = video.currentSrc;
            controls.state("loading");
            failureTimer = setTimeout(() => {
                failureTimer = undefined;
                if (video !== selected || !ownsCard() || document.hidden || waitingForInput || pausedByUser || pausedByHost) return;
                findVideo();
                if (video !== selected || !video.isConnected || visibleDialog()) return;
                if (!video.error && (video.currentSrc !== resource || video.currentTime > position || !video.paused)) return;
                failureSent = true;
                bridge.postMessage(advanced || video.currentTime > 0 ? "mini-card:media-error" : "mini-card:startup-error");
            }, 1800);
        }
        function play(video) {
            if (!ownsCard() || document.hidden || waitingForInput || pausedByHost || pausedByUser || visibleDialog()) return;
            if (video.error) { reportIfStillFailed(video); return; }
            if (!video.paused) return;
            const attempt = ++playAttempt;
            let retriedMuted = false;
            controls.state("loading");
            function failed(error) {
                if (attempt !== playAttempt || video !== selected || document.hidden || waitingForInput || pausedByHost || pausedByUser) return;
                if (error.name === "NotAllowedError") {
                    if (!retriedMuted && !video.muted) {
                        retriedMuted = true;
                        video.muted = true;
                        fallbackMuted = true;
                        video.play().catch(failed);
                    } else {
                        controls.state("idle");
                        notifyReady();
                    }
                } else if (error.name !== "AbortError") {
                    reportIfStillFailed(video);
                }
            }
            video.play().catch(failed);
        }
        function togglePlayback(event) {
            if (!selected) return;
            allowPlayback(event);
            pausedByHost = false;
            if (fallbackMuted) { selected.muted = false; fallbackMuted = false; }
            pausedByUser = !(selected.paused || selected.ended);
            if (pausedByUser) selected.pause(); else play(selected);
        }
        function releaseVideo() {
            clearTimeout(failureTimer);
            failureTimer = undefined;
            failureSent = false;
            ++playAttempt;
            if (!selected) return;
            controls.remove();
            controls = null;
            selected.removeAttribute("data-mini-card-video");
            selected.pause();
            selected = null;
        }
        function clearWaitingBadge() {
            if (waitingBadge) { waitingBadge.remove(); waitingBadge = null; }
        }
        function fit(video) {
            clearWaitingBadge();
            if (video === selected) return;
            releaseVideo();
            selected = video;
            // The same work can remount its media after a dialog closes.
            if ((pausedByUser || pausedByHost) && !video.paused) video.pause();
            fallbackMuted = false;
            video.setAttribute("data-mini-card-video", "");
            controls = attachCardControls(video, togglePlayback, () => pausedByUser || pausedByHost,
                () => reportIfStillFailed(video));
            play(video);
            if (!video.error && (video.readyState >= 2 || video.poster)) notifyReady();
        }
        function findVideo() {
            if (!ownsCard()) return;
            if (visibleDialog()) {
                clearWaitingBadge();
                releaseVideo();
                notifyReady();
                return;
            }
            if (selected && selected.isConnected && !selected.error) return;
            if (selected && !selected.isConnected) releaseVideo();
            // Let the site replace a failed startup element in the active player.
            const scope = (selected && selected.closest('[data-e2e="feed-active-video"],[data-mini-player-frame]')) || document;
            const videos = Array.from(scope.querySelectorAll("video")).filter(v =>
                (v.currentSrc || v.src || v.querySelector("source")) && v.getClientRects().length);
            const score = v => {
                const r = v.getBoundingClientRect();
                return Math.max(0, Math.min(innerWidth, r.right) - Math.max(0, r.left)) *
                    Math.max(0, Math.min(innerHeight, r.bottom) - Math.max(0, r.top)) + (v.paused ? 0 : 1);
            };
            videos.sort((a, b) => Number(!!a.error) - Number(!!b.error) || score(b) - score(a));
            if (videos.length && (!selected || !videos[0].error)) fit(videos[0]);
        }
        function start() {
            installPlaybackSurface();
            const style = document.createElement("style");
            style.textContent = '[data-mini-card-controls]::backdrop{background:transparent!important;pointer-events:none!important}';
            document.head.appendChild(style);
            let scheduled = false;
            function queue() {
                if (scheduled) return;
                scheduled = true;
                setTimeout(() => { scheduled = false; findVideo(); }, 70);
            }
            new MutationObserver(queue).observe(document.body, { childList:true, subtree:true, attributes:true,
                attributeFilter:["src","open","aria-modal","aria-hidden"] });
            document.addEventListener("play", e => {
                if (ownsCard() && (pausedByUser || pausedByHost) && e.target instanceof HTMLVideoElement)
                    e.target.pause();
            }, true);
            document.addEventListener("playing", e => {
                if (e.target !== selected) return;
                advanced = true;
                clearTimeout(failureTimer);
                failureTimer = undefined;
            }, true);
            document.addEventListener("loadeddata", e => {
                findVideo();
                if (e.target === selected) { play(selected); notifyReady(); }
            }, true);
            window.addEventListener("keydown", e => {
                if (!ownsCard() || !selected || !e.isTrusted || e.repeat || e.altKey || e.ctrlKey || e.metaKey ||
                    (e.key !== " " && e.key !== "MediaPlayPause") || visibleDialog() ||
                    e.composedPath().some(n => n instanceof Element && n.matches("input,textarea,button,a,[role=button],[contenteditable=true],[data-mini-card-controls]"))) return;
                e.preventDefault();
                e.stopImmediatePropagation();
                togglePlayback(e);
            }, true);
            document.addEventListener("click", e => {
                if (!ownsCard() || e.target !== selected || !e.isTrusted) return;
                e.stopImmediatePropagation();
                togglePlayback(e);
            }, true);
            findVideo();
            checkAutoplay();
            // A site error or verification page must remain reachable if there is no player.
            setTimeout(() => {
                if (ready || !ownsCard()) return;
                if (!selected && !visibleDialog()) {
                    waitingBadge = document.createElement("div");
                    waitingBadge.style.cssText = "position:fixed!important;bottom:4%!important;left:5px!important;z-index:2147483647!important;pointer-events:none!important";
                    const shadow = waitingBadge.attachShadow({mode:"closed"});
                    shadow.innerHTML = '<style>' + badgeStyle + '</style><span class="state" role="status"></span>';
                    const badge = shadow.querySelector("span");
                    showCardBadge(badge, "loading", cardText.loading);
                    document.documentElement.appendChild(waitingBadge);
                    setTimeout(() => {
                        if (badge.isConnected) showCardBadge(badge, "", "\u6682\u672a\u627e\u5230\u89c6\u9891\uff0c\u53ef\u8fd4\u56de\u91cd\u8bd5");
                    }, 10000);
                }
                notifyReady();
            }, 6000);
        }
        if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start, {once:true});
        else start();
    }

    if (window.miniDouyinCardPlayer) {
        prepareCardPlayer();
        return;
    }

    const layout = "data-mini-game-window-douyin";
    const listPage = 'html[' + layout + ']';
    const feedPage = 'html[' + layout + '="feed"]';
    const searchPage = 'html[' + layout + '="search"]';
    const listContainers = listPage + ' :is(body, #root, #douyin-right-container, .parent-route-container, ' +
        '.route-scroll-container, .discover-tab-container, .jingxuanFeedList, .jingxuan-scroll-element, ' +
        '#search-body-container, #search-content-area, #search-content-area > div, #search-result-container)';
    const feedGrid = feedPage + ' :is(.jingxuan-scroll-element, .jingxuanFeedList, ' +
        '.jingxuan-scroll-element *, .jingxuanFeedList *):has(> .discover-video-card-item)';
    const searchGrid = searchPage + ' :is(#search-result-container:has(> [id^="waterfall_item"], > .search-result-card), ' +
        '#search-result-container :is(ul[data-e2e="scroll-list"], :has(> [id^="waterfall_item"])))';

    function portraitRule(selector, declarations) {
        const rule = ' { ' + declarations + ' }\n';
        return selector.replace(/^html/, 'html[data-mini-douyin-portrait]') + rule +
            '@media (orientation: portrait) { ' + selector + rule + '}\n';
    }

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

    function singleCardList(bridge) {
        const cardBox = '.discover-video-card-item,.search-result-card,[id^="waterfall_item"],[data-e2e="video-card"],[data-e2e="user-post-list-item"]';
        const videoLinks = 'a[href*="/video/"],a[href*="/note/"],a[href*="modal_id="]';
        const idAttrs = ["data-e2e-vid","data-aweme-id","data-video-id","data-item-id","data-vid","data-awemeid","data-videoid"];
        const idSelector = idAttrs.map(name => "[" + name + "]").join(",");
        const cardSelector = [cardBox,videoLinks,idSelector].join(",");
        const browseLists = '#search-result-container,.jingxuan-scroll-element,.jingxuanFeedList,' +
            '[data-e2e="feed-list"],[data-e2e="recommend-list"],[data-e2e="search-result-list"]';
        let enabled = false, playing = false, index = -1, preferred = "", route = "";
        let records = [], byId = new Map(), live = new Map();
        let host, image, label, duration, observer, timer, pending = false, pendingTimer, hintTimer;
        let emptyTimer, emptyDelayed = false, failedId = "", switchNotice, noticeTimer;
        let detailRoute = "", detailAddress = "", inlineDetail = false;
        // Keep only the list that the user actually clicked. Store it synchronously before a
        // full-page link or a same-document modal changes the address and removes its cards.
        const storageKey = "mini-window:pending-video-click:v2";
        const collectionLists = '[data-e2e="collection-list"],[data-e2e="mix-list"],[data-e2e="episode-list"],' +
            '[data-e2e="video-episode-list"],[data-e2e="video-collection-list"],[data-e2e="video-mix-list"],' +
            '[data-e2e="collection-video-list"],[data-e2e="mix-video-list"],[data-collection-id] [role=list],' +
            '[class*="episode-list" i],[class*="episodeList"],[class*="mix-video-list"],[class*="collection-video-list"]';
        const authorLists = '[data-e2e="user-post-list"],[data-e2e="user-post-list-container"],' +
            '[data-e2e="user-posts"],#user-post-list,[data-e2e="user-post"] [role=list]';
        const itemSelector = cardSelector + ',li,[role=listitem]';
        const unrelated = '[data-e2e*="recommend"],[data-e2e*="related"],[data-e2e*="user-like"],[data-e2e*="favorite"]';
        let source = null, sourceRoot = null, sourceFrame = null, frameObserver = null;
        let pagedScope = null, pagedId = "", pagedDirection = 0;
        function routeKind(url) {
            if (/^\/user\/[^/]+/.test(url.pathname)) return "author";
            if (/^\/(?:collection|mix|series)\/[^/]+/.test(url.pathname)) return "collection";
            if (/^\/(?:jingxuan|search)(?:\/|$)/.test(url.pathname) || url.pathname === "/") return "browse";
            return "";
        }
        function listUrl(address = location.href) {
            const url = new URL(address);
            url.searchParams.delete("modal_id");
            url.hash = "";
            return url;
        }
        function itemData(item) {
            return {id:item.id, src:item.src || "", title:item.title || "", time:item.time || ""};
        }
        function sourceRows(root, kind) {
            const rows = new Map();
            // A curated feed can itself be marked "recommend"; that is its legitimate list.
            const excluded = kind === "browse" ? 'aside,nav,[data-e2e*="related"]' : unrelated;
            if (root) for (const node of root.querySelectorAll(itemSelector)) {
                if (node.closest(excluded)) continue;
                const item = cardInfo(node);
                if (item && !rows.has(item.id)) rows.set(item.id, item);
            }
            return rows;
        }
        function collectionIdentity(root) {
            const owner = root && root.closest("[data-collection-id],[data-mix-id],[data-series-id]");
            return owner && (owner.dataset.collectionId || owner.dataset.mixId || owner.dataset.seriesId) || "";
        }
        function locateRoot(kind, clicked, doc = document, collectionKey = "", anchor = "") {
            if (kind === "browse") {
                if (clicked && clicked.closest('aside,nav,[data-e2e*="related"]')) return null;
                const direct = clicked && clicked.closest(browseLists);
                if (direct) return direct;
                const selector = browseLists + ',main [data-e2e="scroll-list"],#douyin-right-container [data-e2e="scroll-list"]';
                const lists = Array.from(doc.querySelectorAll(selector));
                if (clicked) {
                    const container = lists.find(list => list.contains(clicked));
                    if (container) return container;
                    const card = clicked.closest(cardBox + ',li,[role=listitem]') || clicked.closest(videoLinks);
                    // Take the actual repeated row group before the player can replace it.
                    for (let p = card && card.parentElement; p && !p.matches('body,main,#root,#douyin-right-container'); p = p.parentElement) {
                        if (Array.from(p.children).filter(child => child.matches(itemSelector) || child.querySelector(cardSelector)).length > 1)
                            return p;
                    }
                    return null;
                }
                return (anchor && lists.find(list => sourceRows(list, kind).has(anchor))) || lists[0] || null;
            }
            const selector = kind === "collection" ? collectionLists : authorLists;
            if (clicked && clicked.closest(unrelated)) return null;
            const pageUrl = new URL(doc.URL);
            const matchingPage = kind === routeKind(pageUrl) &&
                (!collectionKey || pageUrl.pathname.split("/").filter(Boolean).pop() === collectionKey);
            function matchesScope(root) {
                const key = collectionIdentity(root);
                return !root.closest(unrelated) && (!collectionKey || key === collectionKey || (!key && matchingPage));
            }
            const exact = clicked ? clicked.closest(selector) : Array.from(doc.querySelectorAll(selector)).find(matchesScope);
            if (exact && matchesScope(exact)) return exact;
            if (!matchingPage) return null;
            // Use the structurally scoped works/episode list, never all links in a profile or the page.
            const list = clicked ? clicked.closest('ul,ol,[role=list],[data-e2e="scroll-list"]') :
                doc.querySelector('[data-e2e="user-detail"] ul[data-e2e="scroll-list"],main ul[data-e2e="scroll-list"],' +
                    '#user-detail-content ul[data-e2e="scroll-list"],[data-e2e="collection-detail"] ul');
            return list && matchesScope(list) && !list.closest('aside') ? list : null;
        }
        // Transfer a click to exactly one navigation. Bind its queue on arrival, even if the
        // user watches for a while before selecting single-card mode.
        let clickTicket, ticketRoot, clickedPreview, visit = location.href, visitId = routeVideoId();
        function takeTicket() {
            try {
                const value = sessionStorage.getItem(storageKey);
                sessionStorage.removeItem(storageKey);
                return value && JSON.parse(value);
            } catch (_) { return null; }
        }
        function writeTicket(ticket) {
            try { sessionStorage.setItem(storageKey, JSON.stringify(ticket)); }
            catch (_) {
                try {
                    const compact = {...ticket, list:{...ticket.list, items:ticket.list.items.map(row => ({id:row.id}))}};
                    sessionStorage.setItem(storageKey, JSON.stringify(compact));
                } catch (_) { takeTicket(); }
            }
        }
        function clickedList(node, id, collection, author = null) {
            const url = listUrl();
            const kind = collection ? "collection" : author ? "author" : routeKind(url) || "current";
            const root = collection || author || (kind !== "current" ? locateRoot(kind, node) : null);
            const rows = sourceRows(root, kind);
            const items = Array.from(rows.values(), itemData);
            if (!rows.has(id)) {
                const after = Array.from(rows.values()).findIndex(row =>
                    !node.contains(row.card) && (node.compareDocumentPosition(row.card) & Node.DOCUMENT_POSITION_FOLLOWING));
                items.splice(after < 0 ? items.length : after, 0, {id});
            }
            const collectionKey = kind === "collection" ? collectionIdentity(root) : "";
            let address = url.href;
            if (collection && routeKind(url) !== "collection") {
                const owner = collection.closest("[data-collection-id],[data-mix-id],[data-series-id]") || collection;
                const links = Array.from(owner.querySelectorAll('a[href]'));
                const targets = [...new Set(links.filter(link => link.origin === location.origin &&
                    routeKind(link) === "collection" && (!collectionKey || link.pathname.split("/").filter(Boolean).pop() === collectionKey))
                    .map(link => listUrl(link.href).href))];
                if (targets.length === 1) address = targets[0];
            }
            return {root, list:{kind, url:address, anchor:id, items, collectionKey}};
        }
        // Navigation can be initiated by an overlay rather than the thumbnail itself.
        // Recover a queue only when the destination is actually present in that list.
        function listedDestination(id) {
            if (!/^\d{6,22}$/.test(id)) return null;
            const kind = routeKind(listUrl());
            if (!kind || isDetail()) return null;
            for (const root of document.querySelectorAll([collectionLists, authorLists,
                    kind === "browse" ? browseLists : ""].filter(Boolean).join(","))) {
                const collection = root.matches(collectionLists) ? root : null;
                const author = root.matches(authorLists) ? root : null;
                if ((collection || author) && root.closest(unrelated)) continue;
                const row = sourceRows(root, collection ? "collection" : author ? "author" : kind).get(id);
                if (row) return clickedList(row.card, id, collection, author);
            }
            return null;
        }
        function selectedSource(id) {
            if (!id) return null;
            const markers = '[aria-current]:not([aria-current="false"]),[aria-selected="true"],[data-active="true"],[data-playing="true"]';
            for (const mark of document.querySelectorAll(markers)) {
                const collection = mark.closest(collectionLists), author = mark.closest(authorLists);
                const row = mark.closest(itemSelector) || mark.querySelector(itemSelector);
                if ((!collection && !author) || !row || row.closest(unrelated)) continue;
                const item = cardInfo(row);
                if (item && item.id === id) return clickedList(row, id, collection, author);
            }
            return null;
        }
        function remember(event) {
            if (!event.isTrusted || !(event.target instanceof Element) || event.button > 0) return;
            if (event.type === "pointerdown") { clickTicket = ticketRoot = null; takeTicket(); }
            const collection = event.target.closest(collectionLists), author = event.target.closest(authorLists);
            if ((isDetail() || inlineDetail) && !collection && !author) return;
            const node = event.target.closest(itemSelector);
            if (!node) return;
            const action = event.target.closest('a[href],button,[role=button]');
            if (action && ((action.matches('a[href]') && !action.matches(videoLinks) &&
                !action.getAttribute("href").startsWith("javascript:") && action.getAttribute("href") !== "#") ||
                (!action.matches('a[href]') && !action.closest(cardBox) && !collection && !author))) return;
            const item = cardInfo(node);
            if (!item && !node.matches(cardBox + ',li,[role=listitem]')) return;
            const id = item ? item.id : "";
            if (clickTicket && clickTicket.list.anchor === id && clickTicket.from === location.href) return;
            const picked = clickedList(node, id, collection, author);
            if (!id && (!picked.root || picked.list.items.length < 2)) return;
            ticketRoot = picked.root;
            clickTicket = {from:location.href, when:Date.now(), list:picked.list};
            clickedPreview = {address:location.href, node:item ? item.card : node, picked};
        }
        function adoptPlayingPreview() {
            if (isDetail() || hasListPreview() || !clickedPreview || clickedPreview.address !== location.href) return;
            const {node, picked} = clickedPreview;
            if (!node.isConnected) return;
            const video = node.querySelector("video");
            if (!video || video.paused || video.ended || !video.getClientRects().length) return;
            const item = cardInfo(node);
            if (!item || !item.id || (picked.list.anchor && picked.list.anchor !== item.id)) return;
            const list = picked.list.anchor ? picked.list :
                clickedList(node, item.id, node.closest(collectionLists), node.closest(authorLists)).list;
            attachSource({list}, picked.root);
            inlineVideo = video;
            inlineUrl = location.href;
        }
        // Some clickable cards expose the work ID only when their detail address opens.
        function bindClick(ticket, id) {
            if (ticket && ticket.list && Array.isArray(ticket.list.items) && ticket.list.anchor === "" && /^\d{6,22}$/.test(id)) {
                const rows = ticket.list.items;
                const slot = rows.findIndex(row => row.id === "");
                if (slot < 0) return false;
                if (rows.some(row => row.id === id)) rows.splice(slot, 1);
                else rows[slot].id = id;
                ticket.list.anchor = id;
            }
            return matchesClick(ticket, id);
        }
        function matchesClick(ticket, id) {
            if (!ticket || !ticket.list || !/^\d{6,22}$/.test(id) || ticket.list.anchor !== id ||
                !Array.isArray(ticket.list.items) || !["current","author","collection","browse"].includes(ticket.list.kind))
                return false;
            try {
                return new URL(ticket.list.url).origin === location.origin && new URL(ticket.from).origin === location.origin &&
                    Date.now() - ticket.when >= 0 && Date.now() - ticket.when < 30000;
            } catch (_) { return false; }
        }
        function attachSource(ticket, root) {
            source = ticket ? ticket.list : null;
            sourceRoot = root || null;
            closeSourceFrame();
        }
        function arrived(traversal = false) {
            if (!traversal && visit === location.href) return;
            if (traversal) { detailRoute = ""; pending = false; clearTimeout(pendingTimer); queue(); }
            clickedPreview = null;
            const previous = visit, previousId = visitId;
            visit = location.href; visitId = routeVideoId();
            const clicked = !traversal && clickTicket && clickTicket.from === previous && bindClick(clickTicket, visitId);
            if (clicked) attachSource(clickTicket, ticketRoot);
            else if (traversal || !visitId || previousId !== visitId)
                attachSource(null, null);
            clickTicket = ticketRoot = null;
            takeTicket();
        }
        function confirmDestination(target) {
            if (target.origin !== location.origin) return false;
            const id = routeVideoId(target);
            if (!id) return false;
            if (!clickTicket || clickTicket.from !== location.href || !bindClick(clickTicket, id)) {
                // A modal can be replaced by a full document for the very same playing work.
                const picked = source && source.anchor === id && routeVideoId() === id
                    ? {root:sourceRoot, list:source} : listedDestination(id);
                if (!picked) return false;
                ticketRoot = picked.root;
                clickTicket = {from:location.href, when:Date.now(), list:picked.list};
            }
            clickTicket.to = target.href;
            writeTicket(clickTicket);
            return true;
        }
        window.miniWindowConfirmLink = address => confirmDestination(new URL(address));
        window.addEventListener("pointerdown", remember, true);
        window.addEventListener("click", remember, true);
        if (window.navigation) {
            window.navigation.addEventListener("navigate", event => {
                const target = new URL(event.destination.url);
                if (event.navigationType === "traverse" || event.navigationType === "reload") {
                    clickTicket = ticketRoot = null;
                    attachSource(null, null);
                    takeTicket();
                } else if (confirmDestination(target)) {
                    const ticket = clickTicket;
                    event.signal.addEventListener("abort", () => {
                        if (clickTicket === ticket) { clickTicket = ticketRoot = null; takeTicket(); }
                    }, {once:true});
                } else {
                    clickTicket = ticketRoot = null;
                }
            });
            window.navigation.addEventListener("currententrychange", event => arrived(event.navigationType === "traverse"));
        }
        window.addEventListener("popstate", () => arrived(!window.navigation));
        window.addEventListener("pagehide", () => {
            // An unconfirmed transfer is accepted only with the exact referring list on arrival.
            if (clickTicket && clickTicket.from === location.href) writeTicket(clickTicket);
            closeSourceFrame();
        });
        window.addEventListener("pageshow", event => { if (event.persisted) arrived(true); });
        const delivered = takeTicket();
        const navigationEntry = performance.getEntriesByType("navigation")[0];
        if (delivered && (!navigationEntry || navigationEntry.type === "navigate") &&
            ((delivered.to && routeVideoId(new URL(delivered.to, location.href)) === visitId) ||
                (!delivered.to && document.referrer && delivered.from === document.referrer)) &&
            bindClick(delivered, visitId)) {
            attachSource(delivered, null);
        }
        function enterSource(id) {
            const url = listUrl();
            arrived();
            if ((!source || source.anchor !== id) && hasListPreview() && id) {
                const node = inlineVideo.closest(itemSelector);
                if (node) {
                    const picked = clickedList(node, id, node.closest(collectionLists), node.closest(authorLists));
                    source = picked.list;
                    sourceRoot = picked.root;
                }
            }
            if (!source || source.anchor !== id) {
                const kind = routeKind(url);
                // A profile/search/collection modal already identifies its origin. An episode
                // highlighted beside that video must not replace the originating list.
                const picked = !kind && selectedSource(id);
                sourceRoot = picked ? picked.root : null;
                source = picked ? picked.list : {kind:kind || "current", url:url.href, anchor:id, items:[]};
            }
            records = source.items.filter(row => row && /^\d{6,22}$/.test(row.id)).map(itemData);
            const video = document.querySelector("video[data-mini-clean-video]");
            if (!records.some(row => row.id === id) && /^\d{6,22}$/.test(id))
                records.push(itemData({id, src:video && video.poster}));
            byId = new Map(records.map((row, n) => [row.id,n]));
            index = byId.has(id) ? byId.get(id) : -1;
            if (index >= 0 && video && !records[index].src) records[index].src = video.poster;
            live.clear();
        }
        function closeSourceFrame() {
            if (frameObserver) frameObserver.disconnect();
            frameObserver = null;
            if (sourceFrame) {
                if (sourceRoot && sourceRoot.ownerDocument !== document) sourceRoot = null;
                sourceFrame.remove();
                sourceFrame = null;
            }
            pagedScope = null;
            pagedId = "";
            pagedDirection = 0;
        }
        function openSourceFrame() {
            if (sourceFrame || !source || !source.url) return;
            const url = new URL(source.url);
            if (url.origin !== location.origin || routeKind(url) !== source.kind) return;
            // A standalone detail no longer contains its source list. Load just the confirmed list
            // in the current session, without navigating or interrupting the visible player.
            const frame = document.createElement("iframe");
            sourceFrame = frame;
            frame.tabIndex = -1;
            frame.inert = true;
            frame.setAttribute("aria-hidden", "true");
            frame.setAttribute("allow", "autoplay 'none'");
            frame.style.cssText = "position:fixed!important;inset:0!important;width:100%!important;height:100%!important;" +
                "opacity:0!important;border:0!important;pointer-events:none!important;z-index:-1!important";
            frame.addEventListener("load", () => {
                if (sourceFrame !== frame) return;
                if (frameObserver) frameObserver.disconnect();
                const doc = frame.contentDocument;
                if (!doc || listUrl(doc.URL).href !== url.href || !doc.body) return;
                doc.querySelectorAll("video,audio").forEach(media => { media.muted = true; media.pause(); });
                doc.addEventListener("play", event => { event.target.muted = true; event.target.pause(); }, true);
                frameObserver = new MutationObserver(queue);
                frameObserver.observe(doc.body, {childList:true,subtree:true,attributes:true,attributeFilter:["href","data-e2e-vid","data-aweme-id","data-video-id"]});
                queue();
            });
            frame.src = url.href;
            document.body.appendChild(frame);
        }
        function advanceList(scope, edge, sign) {
            if (!edge || (pagedScope === scope && pagedId === edge.id && pagedDirection === sign)) return;
            pagedScope = scope;
            pagedId = edge.id;
            pagedDirection = sign;
            const doc = scope.ownerDocument;
            for (let p = edge.card.parentElement; p; p = p.parentElement) {
                if (p.scrollHeight > p.clientHeight + 2 && /auto|scroll/.test(doc.defaultView.getComputedStyle(p).overflowY)) {
                    p.scrollTo({top:sign < 0 ? 0 : p.scrollHeight, behavior:"instant"});
                    return;
                }
            }
            const scroller = doc.scrollingElement;
            if (scroller && scroller.scrollHeight > scroller.clientHeight + 2)
                scroller.scrollTo({top:sign < 0 ? 0 : scroller.scrollHeight,behavior:"instant"});
            if (doc === document && doc.documentElement.hasAttribute("data-mini-playback")) openSourceFrame();
        }
        function scanSource() {
            if (!source || index < 0) return;
            if (source.kind === "current") {
                const picked = selectedSource(records[index].id);
                if (!picked) return;
                source = picked.list;
                sourceRoot = picked.root;
            }
            let scope = sourceRoot && sourceRoot.isConnected ? sourceRoot : null;
            if (scope && scope.ownerDocument !== document && (!sourceFrame || sourceFrame.contentDocument !== scope.ownerDocument ||
                listUrl(scope.ownerDocument.URL).href !== source.url)) scope = null;
            if (scope && source.collectionKey && collectionIdentity(scope) && collectionIdentity(scope) !== source.collectionKey) scope = null;
            const sameList = source.url === listUrl().href && routeKind(listUrl()) === source.kind;
            if (!scope && (sameList || (source.kind === "collection" && source.collectionKey)))
                scope = locateRoot(source.kind, null, document, source.collectionKey, source.anchor);
            if (!scope && pending) openSourceFrame();
            if (sourceFrame) {
                const doc = sourceFrame.contentDocument;
                if (doc && listUrl(doc.URL).href === source.url) {
                    const frameRoot = locateRoot(source.kind, null, doc, source.collectionKey, source.anchor);
                    if (frameRoot && frameRoot.querySelector(itemSelector)) scope = frameRoot;
                }
            }
            if (!scope) return;
            const rows = sourceRows(scope, source.kind);
            if (!rows.size) return;
            const first = rows.values().next().value, last = Array.from(rows.values()).pop();
            const overlaps = records.some(row => rows.has(row.id));
            // A virtual list may replace every row. Append a disjoint batch only directly
            // after scrolling the known last item in the same live list.
            const adjacent = pending && pagedScope === scope && pagedDirection === pending &&
                pagedId === records[pending < 0 ? 0 : records.length - 1].id;
            if (!overlaps && !adjacent) {
                // A reopened source starts at its first page; first locate the known work.
                if (pending && scope.ownerDocument !== document) advanceList(scope, last, 1);
                return;
            }
            sourceRoot = scope;
            const currentId = records[index].id;
            const known = new Map(records.map(row => [row.id, row]));
            let fresh = [], previous;
            for (const item of rows.values()) {
                const existing = known.get(item.id);
                if (existing) {
                    if (fresh.length) { records.splice(records.indexOf(existing), 0, ...fresh); fresh = []; }
                    if (item.src) existing.src = item.src;
                    previous = existing;
                } else fresh.push(itemData(item));
            }
            if (fresh.length) records.splice(previous ? records.indexOf(previous) + 1 :
                (adjacent && pending < 0 ? 0 : records.length), 0, ...fresh);
            byId = new Map(records.map((row, n) => [row.id,n]));
            live = new Map(Array.from(rows, ([id, item]) => [id,item.card]));
            index = byId.get(currentId);
            if (pending && !hasNeighbor(pending)) advanceList(scope, pending < 0 ? first : last, pending);
        }
        function resetEmptyWait() {
            clearTimeout(emptyTimer);
            emptyTimer = undefined;
            emptyDelayed = false;
        }
        function hint(text, temporary, state = "") {
            if (!label) return;
            clearTimeout(hintTimer);
            showCardBadge(label, state, text);
            if (temporary) hintTimer = setTimeout(draw, 1500);
        }
        function build() {
            host = document.createElement("div");
            host.style.cssText = "all:initial!important;display:block!important;position:fixed!important;inset:0!important;margin:0!important;padding:0!important;border:0!important;z-index:2147483646!important;overflow:hidden!important;";
            const shadow = host.attachShadow({ mode:"closed" });
            shadow.innerHTML = '<style>' + badgeStyle + ':host{color-scheme:light}button{position:absolute;inset:0;width:100%;height:100%;display:block;overflow:hidden;' +
                'padding:0;border:0;margin:0;outline:0;background:#eeedea;color:#494640;cursor:pointer;font:14px system-ui;text-align:center}' +
                'img{position:absolute;inset:0;width:100%;height:100%;object-fit:cover;border:0}img:not([src]){display:none}' +
                'small{position:absolute;right:3%;bottom:4%;color:white;text-shadow:0 1px 3px #333;font:12px system-ui}' +
                '.state{position:relative}</style>' +
                '<button type="button"><img alt=""><small></small><span class="state" role="status" aria-live="polite"></span></button>';
            image = shadow.querySelector("img");
            duration = shadow.querySelector("small");
            label = shadow.querySelector("span");
            image.onerror = () => { image.removeAttribute("src"); };
            shadow.querySelector("button").addEventListener("click", () => {
                if (index < 0) { resetEmptyWait(); queue(); return; }
                playing = true;
                openCurrent();
            });
            document.documentElement.appendChild(host);
            if (typeof host.showPopover === "function") {
                host.setAttribute("popover", "manual");
                try { host.showPopover(); } catch (_) { host.removeAttribute("popover"); }
            }
        }
        function cardInfo(node) {
            const card = node.closest(cardBox) || node;
            const link = node.closest(videoLinks) || node.querySelector(videoLinks) ||
                (card !== node && card.querySelector(videoLinks));
            let id = "";
            if (link) {
                try {
                    const url = new URL(link.href, location.href);
                    if (url.origin === location.origin)
                        id = routeVideoId(url);
                } catch (_) {}
            }
            if (!id) {
                const data = node.closest(idSelector) || card.querySelector(idSelector);
                id = (data && idAttrs.map(name => data.getAttribute(name)).find(value => /^\d{6,22}$/.test(value))) ||
                    (card.id.match(/^waterfall_item[_-]?(\d{6,22})$/) || [])[1] || "";
            }
            if (!/^\d{6,22}$/.test(id)) return null;
            const pic = card.querySelector('img:not([class*="avatar"])'), video = card.querySelector("video");
            let src = pic && (pic.currentSrc || pic.getAttribute("data-src") || pic.getAttribute("src")) || (video && video.poster) || "";
            if (!src) {
                const cover = card.querySelector('[style*="background-image"]');
                if (cover) src = (getComputedStyle(cover).backgroundImage.match(/^url\(["']?(.*?)["']?\)$/) || [])[1] || "";
            }
            const title = card.getAttribute("aria-label") || (pic && pic.alt) || card.getAttribute("title") || "";
            const time = (card.textContent.match(/\b(?:\d{1,2}:)?\d{1,2}:\d{2}\b/) || [""])[0];
            return {id, card, src, title, time};
        }
        function openCurrent() {
            if (index < 0) return;
            failedId = "";
            hint(cardText.loading, false, "loading");
            bridge.postMessage("mini-card:play:" + records[index].id);
        }
        function draw() {
            if (index < 0) {
                hint(emptyDelayed ? "\u6682\u672a\u8bfb\u53d6\u5230\u89c6\u9891\uff0c\u70b9\u51fb\u91cd\u8bd5" : "\u6b63\u5728\u8bfb\u53d6\u89c6\u9891\u2026", false, emptyDelayed ? "" : "loading");
                return;
            }
            const item = records[index];
            if (item.src) {
                if (image.getAttribute("src") !== item.src) image.src = item.src;
            } else image.removeAttribute("src");
            image.parentNode.setAttribute("aria-label", item.title || "\u64ad\u653e\u89c6\u9891");
            duration.textContent = item.time;
            const state = playing ? "loading" : "idle";
            if (failedId === item.id) hint("\u52a0\u8f7d\u5931\u8d25\uff0c\u70b9\u51fb\u91cd\u8bd5", false);
            else hint(cardText[state], false, state);
        }
        function revealSource() {
            const node = index >= 0 && live.get(records[index].id);
            if (node && node.isConnected && (!detailRoute || node.ownerDocument !== document))
                node.scrollIntoView({block:"center",inline:"nearest",behavior:"instant"});
        }
        function setInlineDetail(on) {
            if (inlineDetail === on) return;
            inlineDetail = on;
            document.documentElement.toggleAttribute("data-mini-inline-card", on);
            if (on && hasListPreview()) bridge.postMessage("mini-douyin:preview-open");
            bridge.postMessage(on ? "mini-card:inline" : "mini-card:background");
            if (refreshInlinePlayback) refreshInlinePlayback();
        }
        function showCovers() {
            setInlineDetail(false);
            if (!coverOnly) {
                coverOnly = true;
                document.querySelectorAll("video,audio").forEach(media => media.pause());
                if (refreshInlinePlayback) refreshInlinePlayback();
            }
        }
        function clearSwitchNotice() {
            clearTimeout(noticeTimer);
            if (switchNotice) { switchNotice.remove(); switchNotice = null; }
        }
        function showSwitchLimit(sign) {
            const message = !source || source.kind === "current" || index < 0 ? "\u672a\u8bfb\u53d6\u5230\u5f53\u524d\u64ad\u653e\u5217\u8868" :
                sign < 0 ? "\u6682\u65e0\u4e0a\u4e00\u6761" : "\u6682\u65e0\u4e0b\u4e00\u6761";
            if (!inlineDetail) { if (host) hint(message, true); return; }
            clearSwitchNotice();
            switchNotice = document.createElement("span");
            switchNotice.setAttribute("role", "status");
            switchNotice.textContent = message;
            switchNotice.style.cssText = "position:fixed!important;bottom:18%!important;left:50%!important;transform:translateX(-50%)!important;" +
                "white-space:nowrap!important;pointer-events:none!important;padding:3px 7px!important;border-radius:8px!important;" +
                "background:#171717ba!important;color:white!important;font:12px system-ui!important;z-index:2147483647!important";
            document.documentElement.appendChild(switchNotice);
            noticeTimer = setTimeout(clearSwitchNotice, 1600);
        }
        function hasNeighbor(sign) {
            return index >= 0 && index + sign >= 0 && index + sign < records.length;
        }
        function step(sign) {
            if (!enabled || (!inlineDetail && (!host || host.style.display === "none"))) return;
            if (index < 0) { if (inlineDetail) showSwitchLimit(sign); return; }
            if (detailRoute) scanSource();
            if (pending === sign && !hasNeighbor(sign)) return;
            clearTimeout(pendingTimer);
            pending = false;
            const target = index + sign;
            if (target >= 0 && target < records.length) {
                clearSwitchNotice();
                if (inlineDetail) {
                    showCovers();
                    if (!host) build();
                    host.style.setProperty("display","block","important");
                }
                failedId = "";
                index = target;
                draw();
                revealSource();
                if (playing) openCurrent();
            } else if ((detailRoute && source && source.kind !== "current") || (!detailRoute && sign > 0)) {
                pending = sign;
                pagedScope = null; pagedId = "";
                if (detailRoute) scanSource();
                const node = !detailRoute && live.get(records[index].id);
                if (node) {
                    node.scrollIntoView({block:"start",behavior:"instant"});
                    let scroller = document.scrollingElement;
                    for (let p = node.parentElement; p; p = p.parentElement) {
                        if (p.scrollHeight > p.clientHeight + 3 && /auto|scroll/.test(getComputedStyle(p).overflowY)) {
                            scroller = p; break;
                        }
                    }
                    if (scroller) scroller.scrollTo({top:scroller.scrollHeight,behavior:"instant"});
                }
                queue();
                pendingTimer = setTimeout(() => {
                    pending = false;
                    closeSourceFrame();
                    showSwitchLimit(sign);
                }, detailRoute ? 15000 : 2000);
            } else showSwitchLimit(sign);
        }
        function scan() {
            timer = undefined;
            if (!enabled) return;
            const key = location.pathname + location.search;
            const retainedPreview = detailRoute && coverOnly && !inlineDetail && detailAddress === location.href;
            if (isDetail() || hasListPreview() || retainedPreview) {
                const previewNode = hasListPreview() && inlineVideo.closest(itemSelector);
                const previewItem = previewNode && cardInfo(previewNode);
                const id = routeVideoId() || (previewItem && previewItem.id) || (retainedPreview && detailRoute) || preferred;
                const currentDetail = id || key;
                if (detailRoute !== currentDetail) {
                    clearTimeout(pendingTimer);
                    pending = false;
                    clearSwitchNotice();
                    detailRoute = currentDetail;
                    detailAddress = location.href;
                    enterSource(id);
                    preferred = "";
                    playing = true;
                    coverOnly = false;
                    if (host) host.style.setProperty("display","none","important");
                    setInlineDetail(true);
                }
                // The site may still be mounting or buffering its video. Leave that player in place.
                if (inlineDetail) {
                    if (pending && !visibleDialog()) {
                        scanSource();
                        if (hasNeighbor(pending)) step(pending);
                    }
                    return;
                }
                if (visibleDialog()) { if (host) host.style.setProperty("display","none","important"); return; }
                if (!host) { build(); draw(); }
                host.style.setProperty("display","block","important");
                if (pending) {
                    scanSource();
                    if (hasNeighbor(pending)) step(pending);
                }
                return;
            }
            if (detailRoute) {
                closeSourceFrame();
                detailAddress = detailRoute = route = "";
                setInlineDetail(false);
                clearTimeout(pendingTimer);
                pending = playing = false;
            }
            const page = document.documentElement.getAttribute(layout);
            if (!page || visibleDialog()) { if (host) host.style.setProperty("display","none","important"); return; }
            showCovers();
            if (key !== route) { records = []; byId.clear(); live.clear(); index = -1; pending = playing = false; resetEmptyWait(); route = key; }
            const scopes = document.querySelectorAll(page === "search" ? '#search-result-container' :
                '.jingxuan-scroll-element,.jingxuanFeedList');
            const containers = scopes.length ? Array.from(scopes).filter(root => !Array.from(scopes).some(other => other !== root && other.contains(root))) : [document.querySelector("#douyin-right-container") || document.body];
            live = new Map();
            let firstVisible = -1, changed = false;
            for (const scope of containers) for (const node of scope.querySelectorAll(cardSelector)) {
                const info = cardInfo(node);
                if (!info || live.has(info.id)) continue;
                live.set(info.id, info.card);
                let n = byId.get(info.id);
                if (n === undefined) {
                    n = records.length;
                    byId.set(info.id, n);
                    records.push({id:info.id, src:info.src, title:info.title, time:info.time});
                } else {
                    const item = records[n];
                    if ((info.src && item.src !== info.src) || item.time !== info.time || item.title !== info.title) {
                        item.src = info.src || item.src; item.title = info.title; item.time = info.time;
                        if (n === index) changed = true;
                    }
                }
                if (firstVisible < 0) {
                    const r = info.card.getBoundingClientRect();
                    if (r.width && r.height && r.bottom > 0 && r.top < innerHeight) firstVisible = n;
                }
            }
            if (!host) { build(); changed = true; }
            host.style.setProperty("display","block","important");
            if (index < 0 && records.length) {
                index = byId.has(preferred) ? byId.get(preferred) : Math.max(0, firstVisible);
                preferred = "";
                changed = true;
            }
            if (pending && hasNeighbor(pending)) step(pending);
            else if (changed) draw();
            if (records.length) {
                resetEmptyWait();
            } else if (!emptyDelayed && emptyTimer === undefined) {
                draw();
                emptyTimer = setTimeout(() => {
                    if (enabled && index < 0) { emptyDelayed = true; draw(); }
                }, 8000);
            }
        }
        function queue() { if (enabled && timer === undefined) timer = setTimeout(scan, 90); }
        function stop() {
            clearSwitchNotice();
            closeSourceFrame();
            setInlineDetail(false);
            detailAddress = detailRoute = preferred = "";
            enabled = playing = pending = coverOnly = false;
            if (refreshInlinePlayback) refreshInlinePlayback();
            failedId = "";
            if (observer) observer.disconnect();
            clearTimeout(timer); clearTimeout(hintTimer); clearTimeout(pendingTimer); resetEmptyWait();
            timer = undefined;
            if (host) host.remove();
            host = image = label = duration = null;
            records = []; byId.clear(); live.clear(); route = ""; index = -1;
        }
        previewChanged = queue;
        bindCardWheel(() => enabled && (inlineDetail || (host && host.style.display !== "none")) && !visibleDialog(), step);
        window.addEventListener("popstate", queue);
        if (window.navigation) window.navigation.addEventListener("currententrychange", queue);
        return function(message) {
            if (message.startsWith("mini-card:on:") && !enabled) {
                enabled = true;
                preferred = message.slice("mini-card:on:".length);
                adoptPlayingPreview();
                // List startup stays on a cover; switching an open detail keeps its existing media clock.
                if (!isDetail() && !hasListPreview() && routeKind(listUrl()) === "browse") showCovers();
                observer = new MutationObserver(queue);
                observer.observe(document.body,{childList:true,subtree:true,attributes:true,attributeFilter:["src","href","data-src","srcset"]});
                scan();
            } else if (message === "mini-card:off" && enabled) stop();
            else if (enabled && (message === "mini-card:next" || message === "mini-card:previous")) step(message.endsWith("next") ? 1 : -1);
            else if (enabled && (message === "mini-card:cover" || message.startsWith("mini-card:failed:"))) {
                if (message === "mini-card:cover") failedId = "";
                else {
                    const id = message.slice("mini-card:failed:".length);
                    if (index < 0 || records[index].id !== id) return;
                    failedId = id;
                }
                playing = pending = false;
                clearTimeout(pendingTimer);
                if (inlineDetail) {
                    if (index < 0) { bridge.postMessage("mini-card:return-list"); return; }
                    showCovers();
                }
                if (!host) build();
                host.style.setProperty("display","block","important");
                draw();
            }
        };
    }

    function syncLayout() {
        if (!bridge) return;
        bridge.addEventListener("message", function (event) {
            if (typeof event.data === "string") cardMessage(event.data);
            if (event.data === "mini-douyin:portrait" || event.data === "mini-douyin:auto") {
                document.documentElement.toggleAttribute("data-mini-douyin-portrait", event.data === "mini-douyin:portrait");
            }
        });
        function requestLayout() { bridge.postMessage("mini-douyin:layout?"); }
        window.addEventListener("pageshow", requestLayout);
        requestLayout();
    }

    function preparePage() {
        installPlaybackSurface();
        syncLayout();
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

        listPage + '[data-mini-douyin-portrait] { --mini-douyin-columns: 1; }\n' +
        '@media (orientation: portrait) { ' + listPage + ' { --mini-douyin-columns: 1; } }\n' +
        feedGrid + ",\n" + searchGrid +
            " { display: grid !important; grid-template-columns: repeat(var(--mini-douyin-columns, 2), minmax(0, 1fr)) !important;" +
            " grid-auto-flow: row !important; gap: 8px !important;" +
            " width: 100% !important; min-width: 0 !important; max-width: 100% !important;" +
            " margin-inline: 0 !important; padding-inline: 8px !important;" +
            " margin-block-start: 0 !important; padding-block-start: 0 !important; box-sizing: border-box !important; }\n" +

        feedGrid + ' > :not(.discover-video-card-item) { grid-column: 1 / -1; }\n' +
        feedGrid + ' > .discover-video-card-item,\n' +
        searchGrid + ' > :is(li:has(.search-result-card), [id^="waterfall_item"]),\n' +
        searchGrid + ' > .search-result-card' +
            " { grid-area: auto !important; min-width: 0 !important; width: auto !important;" +
            " max-width: 100% !important; margin-inline: 0 !important; box-sizing: border-box !important; }\n";
        // Some search layouts place cards at calculated coordinates. Let the portrait grid place them in order.
        const masonryItem = searchGrid + ' > :is([id^="waterfall_item"], .search-result-card, li:has(.search-result-card))';
        style.textContent += portraitRule(masonryItem,
            'position: relative !important; inset: auto !important; transform: none !important;');
        // Some lists group the cards in separate column elements. Stack the groups as well as their cards.
        const column = ':is(div, ul, ol, section):not([id^="waterfall_item"], .search-result-card, .discover-video-card-item)';
        const listGroup = listPage + ' :is(#search-result-container, #search-result-container *, ' +
            '.jingxuan-scroll-element, .jingxuan-scroll-element *, .jingxuanFeedList, .jingxuanFeedList *)';
        const cards = ':is([id^="waterfall_item"], .search-result-card, .discover-video-card-item)';
        const groupedList = listGroup + ':has(> ' + column + ' > ' + cards + ')';
        style.textContent += portraitRule(groupedList, 'display: grid !important; grid-template-columns: minmax(0, 1fr) !important;') +
            portraitRule(groupedList + ' > ' + column + ':has(> ' + cards + ')',
                'display: grid !important; grid-template-columns: minmax(0, 1fr) !important;' +
                ' grid-column: 1 !important; width: 100% !important; min-width: 0 !important;');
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

    // Install the capture listeners before the site's own player can consume the wheel or remove the clicked list.
    const bridge = window.chrome && window.chrome.webview;
    const cardMessage = bridge && singleCardList(bridge);
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", preparePage, { once: true });
    } else {
        preparePage();
    }
})();
