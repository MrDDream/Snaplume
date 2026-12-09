// Snaplume website: screenshot carousel tabs. Without JavaScript the carousel still scrolls horizontally.
(function () {
  document.documentElement.classList.add('js');

  var carousel = document.querySelector('.carousel');
  var tabs = Array.prototype.slice.call(document.querySelectorAll('.tabs [role="tab"]'));
  if (!carousel || !tabs.length) return;
  var slides = Array.prototype.slice.call(carousel.children);
  var reduce = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  function select(index, scroll) {
    tabs.forEach(function (tab, i) {
      var on = i === index;
      tab.setAttribute('aria-selected', on ? 'true' : 'false');
      tab.tabIndex = on ? 0 : -1;
    });
    if (scroll && slides[index]) {
      carousel.scrollTo({ left: slides[index].offsetLeft - carousel.offsetLeft, behavior: reduce ? 'auto' : 'smooth' });
    }
  }

  tabs.forEach(function (tab, i) {
    tab.addEventListener('click', function () { select(i, true); });
    tab.addEventListener('keydown', function (e) {
      var next = null;
      if (e.key === 'ArrowRight') next = (i + 1) % tabs.length;
      else if (e.key === 'ArrowLeft') next = (i - 1 + tabs.length) % tabs.length;
      else if (e.key === 'Home') next = 0;
      else if (e.key === 'End') next = tabs.length - 1;
      if (next === null) return;
      e.preventDefault();
      tabs[next].focus();
      select(next, true);
    });
  });

  // Keep the tabs in sync when the carousel is swiped.
  var timer;
  carousel.addEventListener('scroll', function () {
    clearTimeout(timer);
    timer = setTimeout(function () {
      var index = Math.round(carousel.scrollLeft / carousel.clientWidth);
      select(Math.max(0, Math.min(slides.length - 1, index)), false);
    }, 80);
  }, { passive: true });
})();

// Download section: the package for the visitor's system, chosen for them (a tab per system), with direct links to the
// files of the latest release. Without JavaScript every system is listed, with links to the version written in the page.
(function () {
  var section = document.getElementById('download');
  if (!section) return;
  var tabs = Array.prototype.slice.call(section.querySelectorAll('.dl-picker [role="tab"]'));
  var panels = tabs.map(function (tab) { return document.getElementById(tab.getAttribute('aria-controls')); });
  var linuxNote = section.querySelector('[data-linux-note]');
  var hero = document.querySelector('[data-hero-download]');
  var base = 'https://github.com/MrDDream/Snaplume/releases/download/';
  // The version the page was written for; replaced by the latest release when GitHub answers.
  var version = (section.querySelector('[data-version]') || {}).textContent || '';
  var arm = false;
  var primary = null;   // the download button of the visitor's system, followed by the hero button

  function each(selector, action) {
    Array.prototype.forEach.call(document.querySelectorAll(selector), action);
  }
  function named(pattern) { return pattern.replace(/\{v\}/g, version); }
  function armName(name) { return arm ? name.replace('amd64', 'arm64').replace('x86_64', 'aarch64') : name; }
  function key(i) { return tabs[i].id.replace('os-', ''); }

  function refresh() {
    each('[data-asset]', function (a) {
      a.href = base + 'v' + version + '/' + named((arm && a.getAttribute('data-asset-arm')) || a.getAttribute('data-asset'));
    });
    each('[data-asset-name]', function (e) { e.textContent = named(e.getAttribute('data-asset-name')); });
    each('[data-asset-cmd]', function (e) { e.textContent = armName(named(e.getAttribute('data-asset-cmd'))); });
    each('[data-version]', function (e) { e.textContent = version; });
    each('[data-arch-label]', function (e) { e.textContent = arm ? 'ARM64' : 'x64'; });
    if (hero && primary) hero.href = primary.href;
  }

  function select(i, focus) {
    tabs.forEach(function (tab, j) {
      var on = i === j;
      tab.setAttribute('aria-selected', on ? 'true' : 'false');
      tab.tabIndex = on ? 0 : -1;
      if (panels[j]) panels[j].hidden = !on;
    });
    if (linuxNote) linuxNote.hidden = key(i) === 'windows';
    if (focus) tabs[i].focus();
  }

  tabs.forEach(function (tab, i) {
    tab.addEventListener('click', function () { select(i, false); });
    tab.addEventListener('keydown', function (e) {
      var next = null;
      if (e.key === 'ArrowRight') next = (i + 1) % tabs.length;
      else if (e.key === 'ArrowLeft') next = (i - 1 + tabs.length) % tabs.length;
      else if (e.key === 'Home') next = 0;
      else if (e.key === 'End') next = tabs.length - 1;
      if (next === null) return;
      e.preventDefault();
      select(next, true);
    });
  });

  // The visitor's system: Windows, a Linux family (.deb or .rpm), or one Snaplume does not run on.
  var ua = navigator.userAgent || '';
  var platform = (navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || '';
  var os = '';
  if (/Android|iPhone|iPad|iPod/i.test(ua)) os = 'mobile';
  else if (/Win/i.test(platform) || /Windows/i.test(ua)) os = 'windows';
  else if (/Mac/i.test(platform)) os = navigator.maxTouchPoints > 1 ? 'mobile' : 'mac';   // an iPad asks for the desktop site
  else if (/Linux|X11|CrOS/i.test(platform + ' ' + ua)) os = /Fedora|Red Hat|SUSE|CentOS|Rocky|Alma/i.test(ua) ? 'rpm' : 'deb';
  arm = (os === 'deb' || os === 'rpm') && /aarch64|arm64|armv8/i.test(ua + ' ' + platform);

  each('[data-os-note]', function (note) { note.hidden = note.getAttribute('data-os-note') !== os; });
  var detected = -1;
  tabs.forEach(function (tab, i) { if (key(i) === os) detected = i; });
  select(detected >= 0 ? detected : 0, false);

  // The hero button downloads the file for this system at once, then shows how to install it.
  if (hero && detected >= 0) {
    hero.lastChild.textContent = hero.getAttribute('data-label-' + os) || hero.lastChild.textContent;
    primary = panels[detected] && panels[detected].querySelector('[data-asset]');
    hero.addEventListener('click', function () {
      setTimeout(function () { section.scrollIntoView({ behavior: 'smooth' }); }, 300);
    });
  }
  refresh();

  // Chrome and Edge tell the processor only when asked.
  if ((os === 'deb' || os === 'rpm') && navigator.userAgentData && navigator.userAgentData.getHighEntropyValues) {
    navigator.userAgentData.getHighEntropyValues(['architecture']).then(function (values) {
      if (values.architecture === 'arm') { arm = true; refresh(); }
    }).catch(function () {});
  }

  // The latest published release, if it has the files this page links to (otherwise the written version stays).
  if (window.fetch) {
    fetch('https://api.github.com/repos/MrDDream/Snaplume/releases/latest', { headers: { Accept: 'application/vnd.github+json' } })
      .then(function (response) { return response.ok ? response.json() : null; })
      .then(function (release) {
        if (!release || release.draft || !/^v\d+\.\d+\.\d+$/.test(release.tag_name || '')) return;
        var latest = release.tag_name.slice(1);
        var names = (release.assets || []).map(function (asset) { return asset.name; });
        if (names.indexOf('Snaplume-Setup-' + latest + '.exe') < 0) return;
        version = latest;
        refresh();
      })
      .catch(function () {});
  }
})();
