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
        '.csfdRating:hover .csfdValue{text-decoration:underline;}' +
        '.slide .csfdRating .csfdLogo{font-family:Arial,sans-serif;font-size:.85em;line-height:1.3;letter-spacing:0;padding:.05em .3em;}' +
        '.slide .csfdRating:hover .csfdValue{text-decoration:none;}';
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
            if (!api || !api.accessToken()) return Promise.resolve(null);
            cache[itemId] = fetch(api.getUrl('Csfd/Items/' + itemId), {
                headers: { 'Authorization': 'MediaBrowser Token="' + api.accessToken() + '"' }
            }).then(function (r) {
                if (r.status === 200) return r.json();
                if (r.status !== 204) throw new Error('HTTP ' + r.status);
                return null;
            }).catch(function () {
                setTimeout(function () { delete cache[itemId]; }, 30000);
                return null;
            });
        }
        return cache[itemId];
    }

    function level(rating) {
        return rating == null ? 'csfd-none' : rating >= 70 ? 'csfd-high' : rating >= 30 ? 'csfd-mid' : 'csfd-low';
    }

    function ratingOf(dto) {
        return dto.Rating != null ? dto.Rating : dto.rating;
    }

    // Plugin Media Bar: hodnocení Rotten Tomatoes na snímku nahradí ČSFD. Když ČSFD hodnocení
    // nemá, zůstane původní. Media Bar má tři vzhledy s různou strukturou.
    function renderSlide(slide, dto) {
        var on = dto && (dto.ReplaceMediaBarRating != null ? dto.ReplaceMediaBarRating : dto.replaceMediaBarRating);
        if (!on) return;
        var rating = ratingOf(dto);
        if (rating == null) return;

        function fill(el) {
            el.classList.add('csfdRating', level(rating));
            el.title = 'Hodnocení ČSFD: ' + rating + ' %';
            el.innerHTML = '<span class="csfdLogo">ČSFD</span><span class="csfdValue">' + Number(rating) + '%</span>';
            return el;
        }

        function make(tag, className) {
            var el = document.createElement(tag);
            el.className = className;
            return el;
        }

        // Vzhled "plate": tabulka popisek/hodnota.
        var table = slide.querySelector('.plate-specs');
        if (table) {
            var rows = Array.prototype.slice.call(table.querySelectorAll('.spec-row:not(.is-placeholder)'));
            var row = rows.filter(function (r) {
                var v = r.querySelector('.spec-value');
                return v && /^\d+%$/.test(v.textContent.trim());
            })[0];
            if (!row) {
                row = make('div', 'spec-row');
                row.appendChild(make('dt', 'spec-label'));
                row.appendChild(make('dd', 'spec-value'));
                table.insertBefore(row, table.firstChild);
                var filler = table.querySelector('.is-placeholder');
                if (filler) filler.remove();
            }
            row.querySelector('.spec-label').textContent = 'ČSFD';
            row.querySelector('.spec-value').textContent = rating + '%';
            return;
        }

        var line = slide.querySelector('.spec-line');       // vzhled "marquee"
        var misc = slide.querySelector('.misc-info');       // základní vzhled
        var box = line || misc;
        if (!box) return;
        var critic = box.querySelector(line ? '.spec-critics' : '.critic-rating');
        if (critic) {
            fill(critic);
            return;
        }

        var el = fill(make(line ? 'span' : 'div', line ? 'spec-item spec-critics' : 'critic-rating'));
        var star = box.querySelector(line ? '.spec-rating' : '.star-rating-container');
        if (star) star.parentNode.insertBefore(el, star.nextSibling);
        else box.insertBefore(el, box.firstChild);
    }

    function updateSlides() {
        if (!window.ApiClient || !window.ApiClient.accessToken()) return;
        Array.prototype.forEach.call(document.querySelectorAll('.slide[data-item-id]:not([data-csfd-done])'), function (slide) {
            var id = slide.getAttribute('data-item-id');
            if (!/^[0-9a-f-]{32,36}$/i.test(id)) return;
            slide.setAttribute('data-csfd-done', '');
            load(id.replace(/-/g, '').toLowerCase()).then(function (dto) { renderSlide(slide, dto); });
        });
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

        var rating = ratingOf(dto);
        var count = dto.RatingCount != null ? dto.RatingCount : dto.ratingCount;
        a.classList.add(level(rating));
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
        updateSlides();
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
