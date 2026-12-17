(() => {
    'use strict';
    const hidden = 'data-bytedozor-hidden';
    const selected = 'data-bytedozor-select';
    const item = '.serp-item, .serp-list__card, #search-result > li, [data-cid][data-fast-name]';
    const rail = '.content__right, .serp-layout__right, .serp-list_right, aside, [role="complementary"]';
    const root = 'html, body, main, form, nav, #search-result, .serp-list, .content, .content__left, ' + rail;
    const card = 'article, [role="listitem"], [data-log-node], [data-fast-name], .VanillaReact, .Card';
    const adBox = [
        '.RsyaOrganic', '.AdvRsya', '.AdvRsya-Slot', '.AdvRsyaCrossPage', '.DirectInlineContainer',
        '.DirectInline', '.DirectFeature', '.AdvSnippetFeature', '.DirectStripe', '.direct-view',
        '.serp-adv', '.serp-adv__banner', '.serp-item_type_adv', '.serp-item_type_direct',
        '.Mkb', '.MkbBanner', '.MkbMedia', '.AdvMkb', '.serp-item_type_mkb',
        '[data-fast-name="direct"]', '[data-fast-name="adv"]', '[data-fast-name="mkb"]',
        '[data-fast-name="rsya"]', '[data-fast-name="direct-tgo"]'
    ].join(',');
    const markers = '.AdvLabel, .label_theme_direct, .AdvCaption_variant_promo, [data-ad-label]';
    const adLink = 'a[href*="://yabs.yandex.ru/"], a[href^="//yabs.yandex.ru/"], a[href*="/yabs/"]';
    const media = 'img, video, iframe, picture, [role="img"], [style*="background-image"]';
    const action = 'a,button,[role="button"],[role="link"]';
    const text = value => (value || '').replace(/[\s\u200b-\u200f\u00ad\ufeff]/g, '').toLowerCase();
    const isLabel = value => /^(?:[рp][еe][кk]л[аa][мm][аa]|яндекс\.директ|спонсировано|sponsored)$/.test(text(value));
    const isSearch = () => /^(?:www\.)?(?:yandex|ya)\.ru$/.test(location.hostname) && /^\/search(?:\/|$)/.test(location.pathname);
    const slots = [
        'ins.adsbygoogle', '[data-ad-slot]', '[data-ad-client]', '[data-ad-unit]', '[data-advertisement]',
        '[id^="div-gpt-ad-"]', '[id^="yandex_rtb_"]', '[id^="adfox_"]', '[id^="google_ads_iframe_"]',
        '.ad-slot', '.ads-slot', '.ad-container', '.ad-wrapper', '.ad-unit', '.ad-banner', '.advertisement',
        '.adsbygoogle', '.adsbox', '.ad-placement', '.ads-block', '.adfox', '.yandex-rtb',
        '.reklama', '.reklama-block', '.b-adv', '.advertising-banner', '#ad-banner', '#ad-container',
        'iframe[id^="google_ads_"]', 'iframe[name^="google_ads_"]',
        'iframe[title="Advertisement" i]', 'iframe[title="Реклама"]'
    ].join(',');
    const frames = /(^|\.)(?:doubleclick\.net|googlesyndication\.com|adfox\.ru|yandexadexchange\.net|ads\.adfox\.ru|ads\.vk\.com|an\.yandex\.ru|ad\.mail\.ru)$/i;
    const protectedArea = 'main, [role="main"], header, footer, nav, form, [contenteditable]:not([contenteditable="false"]), [role="dialog"], h1, input, textarea, select';
    const candidates = slots + ',iframe[src],div[aria-label],section[aria-label],article[aria-label],[data-ad-label],.ad-label,.advertisement-label,.sponsored-label';
    function genericTarget(node) {
        if (node.matches(slots)) return true;
        if (node.matches('iframe[src]')) {
            try { return frames.test(new URL(node.getAttribute('src'), document.baseURI).hostname); }
            catch { return false; }
        }
        return (isLabel(node.getAttribute('aria-label')) || /^(?:ad|advertisement)$/i.test(node.getAttribute('aria-label') || ''))
            && !!node.querySelector(media + ',' + action);
    }
    function genericSafe(node) {
        return safe(node) && !node.matches(protectedArea) && !node.querySelector(protectedArea)
            && !node.closest('form,nav,[contenteditable]:not([contenteditable="false"])');
    }
    function scan(scope, found) {
        function visit(node) {
            if (genericTarget(node) && genericSafe(node)) found.add(node);
            else if (node.matches('[data-ad-label],.ad-label,.advertisement-label,.sponsored-label') && isLabel(node.textContent)) {
                const box = node.closest('article,li,[role="listitem"],.card,.banner');
                if (box && genericSafe(box) && box.querySelector(media) && box.querySelector(action)) found.add(box);
            }
        }
        if (scope.matches?.(candidates)) visit(scope);
        for (const node of scope.querySelectorAll(candidates)) visit(node);
    }
    const dirty = new Set();
    let enabled = true;
    let active = false;
    let timer;
    let currentURL = location.href;
    const marked = new Set();
    const manual = new Set();

    function safe(node) {
        return node && !node.matches(root) && !node.querySelector('main,form[role="search"],#search-result,.serp-list')
            && node.querySelectorAll(item).length < 2;
    }

    // A text match alone is insufficient. Never hide the search column or the whole sidebar.
    function target(node, strong) {
        const result = node.closest(item);
        if (result && safe(result)) return result;
        const sidebar = node.closest(rail);
        let candidate = null;
        for (let e = node; e && !e.matches(root); e = e.parentElement) {
            if (!safe(e)) break;
            if (e.matches(adBox)) return e;
            if (sidebar && e.querySelector(media) && e.querySelector(action)) {
                candidate ??= e;
                if (e.matches(card) || e.parentElement === sidebar) break;
            }
            if (!sidebar && e.matches(card) && (strong || e.querySelector(adLink))) return e;
        }
        return candidate || (strong && node.matches(adBox) && safe(node) ? node : null);
    }

    function findAds() {
        const found = new Set();
        const add = node => { if (node && safe(node)) found.add(node); };
        for (const node of document.querySelectorAll(adBox + ',' + markers)) add(target(node, true));
        for (const link of document.querySelectorAll(adLink)) {
            if (link.closest(rail) || link.matches('a[href*="yabs.yandex.ru/"]')) add(target(link, true));
        }
        for (const node of document.querySelectorAll('span,div,small,label,[aria-label],[title],a')) {
            if (node.childElementCount > 10) continue;
            if (!isLabel(node.getAttribute('aria-label')) && !isLabel(node.title)) {
                const value = node.textContent;
                if (value.length > 44 || !isLabel(value)) continue;
            }
            if (node.closest('h1,h2,h3,.OrganicTitle,.OrganicText,form,nav')) continue;
            if (node.closest('a') && !node.closest(rail) && !node.matches(markers)) continue;
            const result = node.closest(item);
            const unit = target(node, false);
            const meta = node.closest('.OrganicSubtitle,.organic__subtitle,[class*="Label"],[class*="Badge"],[class*="Caption"]');
            if (unit && (meta || unit.closest(rail) || unit.querySelector(adLink) ||
                /может\s+заинтересовать/i.test(unit.textContent) || node.matches('[aria-label]') ||
                (result && node.parentElement === result))) add(unit);
            // Some recommendation blocks use a separate heading and an unlabelled list of links.
            if (!result && !unit) {
                for (let p = node.parentElement, i = 0; p && i < 5 && safe(p); i++, p = p.parentElement) {
                    if (p.querySelector(action) && (/может\s+заинтересовать/i.test(p.textContent) ||
                        (p.querySelector(media) && /узнать\s+больше|подробнее\s+на\s+сайте/i.test(p.textContent)))) {
                        add(p);
                        break;
                    }
                }
            }
        }
        return found;
    }

    function refresh(full = true) {
        clearTimeout(timer);
        timer = undefined;
        if (currentURL !== location.href) {
            currentURL = location.href;
            full = true;
            manual.clear();
            stopPicking();
        }
        active = enabled;
        const search = isSearch();
        const next = active && search ? findAds() : new Set();
        if (active) {
            if (full || search || dirty.size > 80) scan(document, next);
            else {
                for (const node of marked) if (node.isConnected) dirty.add(node);
                for (const node of dirty) if (node.isConnected) scan(node, next);
            }
        }
        dirty.clear();
        for (const node of manual) {
            if (active && node.isConnected && safe(node)) next.add(node);
            else manual.delete(node);
        }
        for (const node of marked) {
            if (!next.has(node)) { node.removeAttribute(hidden); marked.delete(node); }
        }
        for (const node of next) {
            if (!node.hasAttribute(hidden)) node.setAttribute(hidden, '');
            marked.add(node);
        }
    }

    function schedule() {
        if (enabled && timer === undefined) timer = setTimeout(() => refresh(false), 120);
    }
    const observer = new MutationObserver(changes => {
        if (!window.document?.documentElement) return;
        if (!isSearch()) for (const change of changes) {
            if (dirty.size > 80) break;
            const target = change.target.nodeType === 1 ? change.target : change.target.parentElement;
            if (!target) continue;
            const container = target.closest('article,li,[role="listitem"],.card,.banner,[aria-label]');
            if (container) dirty.add(container);
            if (change.type === 'attributes') dirty.add(target);
            for (const node of change.addedNodes) if (node.nodeType === 1) dirty.add(node);
        }
        if (dirty.size || marked.size || isSearch() || currentURL !== location.href) schedule();
    });
    function configure(value) {
        enabled = value;
        observer.disconnect();
        if (enabled) observer.observe(document.documentElement, {
            subtree: true, childList: true, characterData: true, attributes: true,
            attributeFilter: ['class', 'id', 'aria-label', 'data-fast-name', 'href', 'title', 'src', 'name',
                'data-ad-slot', 'data-ad-client', 'data-ad-unit', 'data-advertisement', 'data-ad-label']
        });
        else stopPicking();
        refresh();
    }

    let hover = null;
    let prompt = null;
    function pickTarget(node) {
        if (!(node instanceof Element) || node.closest('header,nav,form,footer')) return null;
        const result = node.closest(item);
        if (result && safe(result)) return result;
        const panel = node.closest(rail);
        if (panel) {
            let e = node;
            while (e.parentElement && e.parentElement !== panel && safe(e.parentElement)) {
                if (e.matches(card) || e.matches(adBox)) break;
                e = e.parentElement;
            }
            return safe(e) ? e : null;
        }
        const block = node.closest(adBox + ',' + card);
        if (safe(block)) return block;
        // For unrecognised markup, allow a bounded, highlighted selection by the user.
        let candidate = null;
        for (let e = node; e && safe(e); e = e.parentElement) {
            const rect = e.getBoundingClientRect();
            if (rect.height > innerHeight * 0.75 || rect.width > innerWidth * 0.95) break;
            if (rect.width >= 140 && rect.height >= 40) candidate = e;
        }
        return candidate;
    }
    function highlight(event) {
        hover?.removeAttribute(selected);
        hover = pickTarget(event.target);
        hover?.setAttribute(selected, '');
    }
    function choose(event) {
        event.preventDefault();
        event.stopImmediatePropagation();
        const node = pickTarget(event.target);
        if (node) manual.add(node);
        stopPicking();
        refresh();
    }
    function cancel(event) {
        if (event.key !== 'Escape') return;
        event.preventDefault();
        event.stopImmediatePropagation();
        stopPicking();
    }
    function stopPicking() {
        hover?.removeAttribute(selected);
        hover = null;
        prompt?.remove();
        prompt = null;
        window.removeEventListener('mouseover', highlight, true);
        window.removeEventListener('click', choose, true);
        window.removeEventListener('keydown', cancel, true);
    }
    function startPicking() {
        stopPicking();
        prompt = document.createElement('div');
        prompt.setAttribute('data-bytedozor-prompt', '');
        prompt.textContent = 'Щит · Нажмите на выделенную карточку, чтобы скрыть её. Esc — отмена';
        document.body.append(prompt);
        window.addEventListener('mouseover', highlight, true);
        window.addEventListener('click', choose, true);
        window.addEventListener('keydown', cancel, true);
    }

    chrome.runtime.onMessage.addListener((message, sender, respond) => {
        if (sender.id !== chrome.runtime.id) return;
        if (message.type === 'configure' && typeof message.enabled === 'boolean') configure(message.enabled);
        if (message.type === 'reset') manual.clear();
        refresh();
        if (active && message.type === 'pick') startPicking();
        const count = [...marked].filter(node => !node.parentElement?.closest('[' + hidden + ']')).length;
        respond({enabled, count, manual: manual.size});
    });
    chrome.storage.onChanged.addListener((changes, area) => {
        if (area === 'local' && changes.enabled) configure(changes.enabled.newValue !== false);
    });
    chrome.storage.local.get({enabled:true}, state => configure(state.enabled));
    window.addEventListener('popstate', schedule);
    window.addEventListener('pageshow', schedule);
})();
