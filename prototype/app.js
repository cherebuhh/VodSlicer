(() => {
  'use strict';

  const VOD_LEN = 4 * 3600 + 12 * 60 + 37; // 04:12:37
  const BASE = 'Разбор_патча_и_игры_с_чатом';
  const FOLDER = 'D:\\Записи\\Twitch';

  const QUALITIES = [
    { id: '1080p60', kbps: 6000 },
    { id: '936p60', kbps: 4500 },
    { id: '720p60', kbps: 3000 },
    { id: '480p', kbps: 1500 },
    { id: '360p', kbps: 900 },
    { id: 'audio', kbps: 128, audio: true, i18n: 'q.audio' },
  ];

  const I18N = {
    ru: {
      'proto.label': 'Прототип интерфейса',
      'view.loading': 'Ссылка', 'view.loaded': 'Видео загружено', 'view.downloading': 'Скачивание', 'view.done': 'Готово',
      'tb.settings': 'Настройки',
      'accent.color': 'Цвет акцента Windows',
      'theme.dark': 'Тёмная тема', 'theme.light': 'Светлая тема',
      'page.title': 'Нарезка записи',
      'page.sub': 'Вставьте ссылку на запись Twitch — скачаем только нужный отрезок',
      'url.ph': 'Вставьте ссылку на запись Twitch — например, twitch.tv/videos/2456789012',
      'url.get': 'Получить', 'url.loading': 'Загружаю…',
      'video.badge': 'Запись',
      'video.title': 'Разбор патча, игры с чатом и немного хаоса',
      'video.date': '12 дек 2026', 'video.game': 'Just Chatting', 'video.views': '12,4 тыс.',
      'prop.game': 'Категория', 'prop.views': 'Просмотры', 'prop.len': 'Длительность',
      'sec.quality': 'Качество', 'sec.trim': 'Отрезок', 'sec.folder': 'Папка',
      'quality.est': 'Оценка размера', 'trim.of': 'из',
      'save.change': 'Изменить', 'save.auto': 'Автонумерация',
      'q.audio': 'Только звук',
      'dl.button': 'Скачать отрезок',
      'pg.title': 'Скачиваем отрезок', 'pg.note': 'Фрагменты: 2 431 из 3 920',
      'pg.speed': 'Скорость', 'pg.left': 'Осталось', 'pg.done': 'Скачано', 'pg.cancel': 'Отменить',
      'pg.speedVal': '8,4 МБ/с', 'pg.leftVal': '≈ 2 мин 10 с', 'pg.of': 'из',
      'done.title': 'Отрезок сохранён', 'done.open': 'Открыть файл', 'done.folder': 'Показать в папке', 'done.more': 'Нарезать ещё отрезок',
    },
    en: {
      'proto.label': 'UI prototype',
      'view.loading': 'Link', 'view.loaded': 'Video loaded', 'view.downloading': 'Downloading', 'view.done': 'Done',
      'tb.settings': 'Settings',
      'accent.color': 'Windows accent color',
      'theme.dark': 'Dark theme', 'theme.light': 'Light theme',
      'page.title': 'Trim a recording',
      'page.sub': 'Paste a Twitch VOD link — we will download only the segment you need',
      'url.ph': 'Paste a Twitch VOD link — e.g. twitch.tv/videos/2456789012',
      'url.get': 'Fetch', 'url.loading': 'Fetching…',
      'video.badge': 'VOD',
      'video.title': 'Patch review, chat games and a bit of chaos',
      'video.date': 'Dec 12, 2026', 'video.game': 'Just Chatting', 'video.views': '12.4K',
      'prop.game': 'Category', 'prop.views': 'Views', 'prop.len': 'Duration',
      'sec.quality': 'Quality', 'sec.trim': 'Segment', 'sec.folder': 'Folder',
      'quality.est': 'Estimated size', 'trim.of': 'of',
      'save.change': 'Change', 'save.auto': 'Auto-numbering',
      'q.audio': 'Audio only',
      'dl.button': 'Download segment',
      'pg.title': 'Downloading segment', 'pg.note': 'Fragments: 2,431 of 3,920',
      'pg.speed': 'Speed', 'pg.left': 'Time left', 'pg.done': 'Downloaded', 'pg.cancel': 'Cancel',
      'pg.speedVal': '8.4 MB/s', 'pg.leftVal': '≈ 2 min 10 s', 'pg.of': 'of',
      'done.title': 'Segment saved', 'done.open': 'Open file', 'done.folder': 'Show in folder', 'done.more': 'Cut another segment',
    },
  };

  const state = {
    view: 'loaded', lang: 'ru', theme: 'dark', accent: 'blue',
    existing: 2, quality: '1080p60', start: 1510, end: 3522, saved: null,
  };

  const $ = (id) => document.getElementById(id);
  const app = $('app');
  const board = $('board');
  const stage = document.querySelector('.stage');
  const qualitySelect = $('qualitySelect');
  const qualityDesc = $('qualityDesc');
  const trimDesc = $('trimDesc');
  const fileNameEl = $('fileNameEl');
  const fileHint = $('fileHint');
  const downloadLabel = $('downloadLabel');
  const startInput = $('startInput');
  const endInput = $('endInput');
  const tlFill = $('tlFill');
  const tlStart = $('tlStart');
  const tlEnd = $('tlEnd');
  const getLabel = $('getLabel');
  const pgFile = $('pgFile');
  const pgAmount = $('pgAmount');
  const pgSpeed = $('pgSpeed');
  const pgLeft = $('pgLeft');
  const doneFile = $('doneFile');
  const doneNext = $('doneNext');

  const t = (key) => (I18N[state.lang][key] ?? key);
  const ru = () => state.lang === 'ru';

  /* ---------- formatting ---------- */
  const pad = (n) => String(n).padStart(2, '0');

  function fmtClock(s) {
    s = Math.max(0, Math.round(s));
    return `${pad(Math.floor(s / 3600))}:${pad(Math.floor((s % 3600) / 60))}:${pad(s % 60)}`;
  }

  function fmtDur(s) {
    s = Math.max(0, Math.round(s));
    const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), sec = s % 60;
    return h > 0 ? `${h}:${pad(m)}:${pad(sec)}` : `${pad(m)}:${pad(sec)}`;
  }

  function fmtSize(bytes) {
    const dec = (v, d) => v.toFixed(d).replace('.', ru() ? ',' : '.');
    if (bytes >= 1e9) return dec(bytes / 1e9, 2) + (ru() ? ' ГБ' : ' GB');
    const mb = bytes / 1e6;
    return (mb >= 100 ? mb.toFixed(0) : dec(mb, 1)) + (ru() ? ' МБ' : ' MB');
  }

  function parseClock(str) {
    const m = String(str).trim().match(/^(\d{1,2}):(\d{1,2})(?::(\d{1,2}))?$/);
    if (!m) return null;
    let h = 0, mi = +m[1], se = +m[2];
    if (m[3] !== undefined) { h = +m[1]; mi = +m[2]; se = +m[3]; }
    if (mi > 59 || se > 59) return null;
    return h * 3600 + mi * 60 + se;
  }

  /* ---------- derived values ---------- */
  function currentQuality() { return QUALITIES.find((q) => q.id === state.quality); }
  function extFor(q) { return q.audio ? '.m4a' : '.mp4'; }
  function sizeFor(q) { return (q.kbps * 1000 / 8) * Math.max(0, state.end - state.start); }
  function nextIndex() { return state.existing + 1; }

  function fitBoard() {
    const vw = document.documentElement.clientWidth;
    const s = Math.min(1, (vw - 24) / 1100);
    board.style.transform = `scale(${s})`;
    board.style.marginLeft = Math.max(0, (vw - 1100 * s) / 2) + 'px';
    stage.style.height = Math.ceil(board.offsetHeight * s) + 'px';
  }
  window.addEventListener('resize', fitBoard);

  /* ---------- renderers ---------- */
  function applyLanguage() {
    document.documentElement.lang = state.lang;
    document.querySelectorAll('[data-i18n]').forEach((el) => { el.textContent = t(el.dataset.i18n); });
    document.querySelectorAll('[data-i18n-ph]').forEach((el) => { el.placeholder = t(el.dataset.i18nPh); });
    document.querySelectorAll('[data-i18n-title]').forEach((el) => { el.title = t(el.dataset.i18nTitle); });
  }

  function renderQuality() {
    const q0 = currentQuality();
    qualitySelect.replaceChildren();
    for (const q of QUALITIES) {
      const opt = document.createElement('option');
      opt.value = q.id;
      opt.textContent = `${q.i18n ? t(q.i18n) : q.id}  ·  ≈ ${fmtSize(sizeFor(q))}`;
      qualitySelect.append(opt);
    }
    qualitySelect.value = q0.id;
    qualityDesc.textContent = `${t('quality.est')}: ≈ ${fmtSize(sizeFor(q0))}`;
  }

  function renderTrim(syncInputs = true) {
    if (syncInputs) {
      startInput.value = fmtClock(state.start);
      endInput.value = fmtClock(state.end);
    }
    trimDesc.textContent = `${fmtDur(state.end - state.start)} ${t('trim.of')} ${fmtClock(VOD_LEN)}`;
    const a = (state.start / VOD_LEN) * 100;
    const b = (state.end / VOD_LEN) * 100;
    tlFill.style.left = a + '%';
    tlFill.style.width = (b - a) + '%';
    tlStart.style.left = a + '%';
    tlEnd.style.left = b + '%';
  }

  function hintText() {
    const n = state.existing;
    const nextName = `_${n + 1}${extFor(currentQuality())}`;
    if (n === 0) {
      return ru() ? `Имя свободно — файл станет ${nextName}` : `Name is free — the file will be ${nextName}`;
    }
    let list;
    if (n <= 3) {
      const parts = Array.from({ length: n }, (_, i) => `_${i + 1}`);
      list = parts.join(', ').replace(/, ([^,]*)$/, ru() ? ' и $1' : ' and $1');
    } else {
      list = `_1…_${n}`;
    }
    return ru()
      ? `Уже занято: ${list} — новый файл станет ${nextName}`
      : `Already taken: ${list} — the new file will be ${nextName}`;
  }

  function renderSave() {
    const q = currentQuality();
    const base = document.createElement('span');
    base.textContent = BASE;
    const num = document.createElement('span');
    num.className = 'fnum';
    num.textContent = '_' + nextIndex();
    const ext = document.createElement('span');
    ext.textContent = extFor(q);
    fileNameEl.replaceChildren(base, num, ext);
    fileHint.textContent = hintText();
    downloadLabel.textContent = `${t('dl.button')} · ≈ ${fmtSize(sizeFor(q))}`;
  }

  function renderProgress() {
    const q = currentQuality();
    const total = sizeFor(q);
    pgFile.textContent = `${BASE}_${nextIndex()}${extFor(q)}`;
    pgAmount.textContent = `${fmtSize(total * 0.62)} ${t('pg.of')} ${fmtSize(total)}`;
    pgSpeed.textContent = t('pg.speedVal');
    pgLeft.textContent = t('pg.leftVal');
  }

  function renderDone() {
    const q = currentQuality();
    const ext = extFor(q);
    const saved = state.saved ?? nextIndex();
    doneFile.textContent = `${FOLDER}\\${BASE}_${saved}${ext}`;
    const nextName = `${BASE}_${nextIndex()}${ext}`;
    doneNext.textContent = ru()
      ? `Следующий отрезок сохранится как ${nextName}`
      : `The next segment will be saved as ${nextName}`;
  }

  function renderAll(syncInputs = true) {
    applyLanguage();
    renderQuality();
    renderTrim(syncInputs);
    renderSave();
    renderProgress();
    renderDone();
    getLabel.textContent = state.view === 'loading' ? t('url.loading') : t('url.get');
  }

  /* ---------- state switching ---------- */
  let fetchTimer = null;
  let dlTimer = null;

  function setView(view) {
    if (view === 'done' && state.view !== 'done') {
      state.saved = nextIndex();
      state.existing = state.saved;
    }
    state.view = view;
    app.dataset.view = view;
    document.querySelectorAll('#viewSwitch button').forEach((b) => {
      b.classList.toggle('on', b.dataset.view === view);
    });
    renderAll();
    fitBoard();
  }

  /* ---------- events ---------- */
  document.querySelectorAll('#viewSwitch button').forEach((b) => {
    b.addEventListener('click', () => {
      clearTimeout(fetchTimer); fetchTimer = null;
      clearTimeout(dlTimer); dlTimer = null;
      setView(b.dataset.view);
    });
  });

  document.querySelectorAll('#langSwitch button').forEach((b) => {
    b.addEventListener('click', () => {
      state.lang = b.dataset.lang;
      document.querySelectorAll('#langSwitch button').forEach((x) => x.classList.toggle('on', x === b));
      renderAll();
      fitBoard();
    });
  });

  document.querySelectorAll('#themeSwitch button').forEach((b) => {
    b.addEventListener('click', () => {
      state.theme = b.dataset.theme;
      document.body.classList.toggle('light', state.theme === 'light');
      document.querySelectorAll('#themeSwitch button').forEach((x) => x.classList.toggle('on', x === b));
    });
  });

  document.querySelectorAll('#accentSwitch button').forEach((b) => {
    b.addEventListener('click', () => {
      state.accent = b.dataset.accent;
      document.body.dataset.accent = state.accent;
      document.querySelectorAll('#accentSwitch button').forEach((x) => x.classList.toggle('on', x === b));
    });
  });

  qualitySelect.addEventListener('change', () => {
    state.quality = qualitySelect.value;
    renderAll();
  });

  function applyTimeInput(input, isStart) {
    const v = parseClock(input.value);
    if (v === null) return;
    if (isStart) {
      if (v >= 0 && v < state.end) { state.start = v; renderAll(false); }
    } else if (v > state.start && v <= VOD_LEN) {
      state.end = v; renderAll(false);
    }
  }

  startInput.addEventListener('input', () => applyTimeInput(startInput, true));
  endInput.addEventListener('input', () => applyTimeInput(endInput, false));
  startInput.addEventListener('blur', () => { startInput.value = fmtClock(state.start); });
  endInput.addEventListener('blur', () => { endInput.value = fmtClock(state.end); });

  function fetchInfo() {
    if (state.view === 'loading') return;
    clearTimeout(dlTimer); dlTimer = null;
    setView('loading');
    fetchTimer = setTimeout(() => { fetchTimer = null; setView('loaded'); }, 1400);
  }

  $('getBtn').addEventListener('click', fetchInfo);
  $('urlInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') fetchInfo(); });

  $('downloadBtn').addEventListener('click', () => {
    clearTimeout(fetchTimer); fetchTimer = null;
    setView('downloading');
    clearTimeout(dlTimer);
    dlTimer = setTimeout(() => { dlTimer = null; setView('done'); }, 4500);
  });

  $('cancelBtn').addEventListener('click', () => {
    clearTimeout(dlTimer); dlTimer = null;
    setView('loaded');
  });

  $('moreBtn').addEventListener('click', () => {
    clearTimeout(dlTimer); dlTimer = null;
    setView('loaded');
  });

  /* ---------- init ---------- */
  document.body.dataset.accent = state.accent;
  setView('loaded');
})();
