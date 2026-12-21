/* ČSFD odznak hodnocení pro webového klienta Jellyfin (vkládá plugin ČSFD přes File Transformation). */
(function () {
    'use strict';
    if (window.__csfdBadgeLoaded) return;
    window.__csfdBadgeLoaded = true;

    var cache = {};      // itemId -> Promise<dto|null>
    var scheduled = false;

    var style = document.createElement('style');
    style.textContent =
        '.csfdRating{display:inline-flex;align-items:center;gap:.35em;text-decoration:none;color:inherit;}' +
        '.csfdRating .csfdLogo{font-weight:700;font-size:.75em;letter-spacing:.02em;padding:.15em .4em;border-radius:.3em;color:#fff;background:#ba0305;}' +
        '.csfdRating.csfd-mid .csfdLogo{background:#658db4;}' +
        '.csfdRating.csfd-low .csfdLogo{background:#535353;}' +
        '.csfdRating.csfd-none .csfdLogo{background:#999;}' +
        '.csfdRating:hover .csfdValue{text-decoration:underline;}';
    document.head.appendChild(style);

    function currentItemId() {
        var m = /[?&]id=([0-9a-fA-F-]{32,36})/.exec(window.location.hash || window.location.search);
        return m ? m[1].replace(/-/g, '').toLowerCase() : null;
    }

    function visible(el) {
        return el && el.offsetParent !== null;
    }

    function load(itemId) {
        if (!cache[itemId]) {
            var api = window.ApiClient;
            if (!api) return Promise.resolve(null);
            cache[itemId] = fetch(api.getUrl('Csfd/Items/' + itemId), {
                headers: { 'Authorization': 'MediaBrowser Token="' + api.accessToken() + '"' }
            }).then(function (r) {
                return r.status === 200 ? r.json() : null;
            }).catch(function () {
                delete cache[itemId];
                return null;
            });
        }
        return cache[itemId];
    }

    function render(container, dto) {
        var old = container.querySelector('.csfdRating');
        if (old) old.remove();
        if (!dto) return;

        var a = document.createElement('a');
        a.className = 'mediaInfoItem csfdRating';
        a.href = dto.Url || dto.url;
        a.target = '_blank';
        a.rel = 'noopener noreferrer';

        var rating = dto.Rating != null ? dto.Rating : dto.rating;
        var count = dto.RatingCount != null ? dto.RatingCount : dto.ratingCount;
        a.classList.add(rating == null ? 'csfd-none' : rating >= 70 ? 'csfd-high' : rating >= 30 ? 'csfd-mid' : 'csfd-low');
        a.title = rating == null
            ? 'ČSFD – zatím bez hodnocení'
            : 'Hodnocení ČSFD: ' + rating + ' %' + (count ? ' (' + count.toLocaleString('cs-CZ') + ' hodnocení)' : '');

        var logo = document.createElement('span');
        logo.className = 'csfdLogo';
        logo.textContent = 'ČSFD';
        var value = document.createElement('span');
        value.className = 'csfdValue';
        value.textContent = rating == null ? '–' : rating + ' %';
        a.appendChild(logo);
        a.appendChild(value);

        var hide = dto.HideCriticRating != null ? dto.HideCriticRating : dto.hideCriticRating;
        var critic = container.querySelector('.mediaInfoCriticRating');
        if (critic && hide) critic.style.display = 'none';

        // Za hvězdičku (komunitní hodnocení), jinak na konec.
        var star = container.querySelector('.starRatingContainer, .mediaInfoCriticRating');
        if (star && star.parentNode && star.parentNode.parentNode === container) star = star.parentNode;
        if (star && star.parentNode === container) container.insertBefore(a, star.nextSibling);
        else container.appendChild(a);
    }

    // Odkaz vedle IMDb a TMDB. Server ho posílá sám, jakmile má položka ČSFD ID; při prvním
    // otevření se ale ID teprve dohledává, proto ho tady doplníme.
    function renderLink(dto) {
        var url = dto && (dto.Url || dto.url);
        if (!url) return;
        Array.prototype.filter.call(document.querySelectorAll('.itemExternalLinks'), function (box) {
            var page = box.closest('.page');
            return !page || !page.classList.contains('hide');
        }).forEach(function (box) {
            if (box.querySelector('a[href*="csfd.cz/"]')) return;
            if (box.querySelector('a')) box.appendChild(document.createTextNode(', '));
            var a = document.createElement('a');
            a.className = 'button-link emby-button';
            a.href = url;
            a.target = '_blank';
            a.rel = 'noopener noreferrer';
            a.textContent = 'ČSFD';
            box.appendChild(a);
            box.classList.remove('hide');
        });
    }

    function update() {
        scheduled = false;
        var itemId = currentItemId();
        if (!itemId || !/details/i.test(window.location.hash || window.location.pathname)) return;

        var containers = Array.prototype.filter.call(
            document.querySelectorAll('.itemMiscInfo-primary'), visible);
        containers.forEach(function (c) {
            if (c.getAttribute('data-csfd-item') === itemId && c.querySelector('.csfdRating')) return;
            c.setAttribute('data-csfd-item', itemId);
            load(itemId).then(function (dto) {
                if (currentItemId() !== itemId) return;
                render(c, dto);
                renderLink(dto);
            });
        });
    }

    function schedule() {
        if (!scheduled) {
            scheduled = true;
            setTimeout(update, 150);
        }
    }

    new MutationObserver(schedule).observe(document.body, { childList: true, subtree: true });
    window.addEventListener('hashchange', schedule);
    window.addEventListener('popstate', schedule);
    schedule();
})();
