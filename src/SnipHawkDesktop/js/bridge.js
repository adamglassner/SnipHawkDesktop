/*
 * SnipHawk Desktop bridge: runs SnipHawk's own core.js (the same macro engine as the extension)
 * inside the desktop app. `host` is supplied by the app (time zones, counters, clipboard history).
 * © Bytehawk Studio
 */
(function (g) {
  'use strict';

  // Time zones: use the app's Windows time zone data when the script engine has no Intl.
  function intlWorks() {
    try { return typeof Intl !== 'undefined' && !!new Intl.DateTimeFormat('en-US', { timeZone: 'America/Chicago' }).formatToParts(new Date()).length; }
    catch (e) { return false; }
  }
  if (!intlWorks()) {
    const DTF = function (locale, opts) {
      const o = opts || {};
      const tz = o.timeZone || '';
      if (tz && !host.ZoneOk(String(tz))) throw new RangeError('Invalid time zone: ' + tz);
      return {
        formatToParts(d) {
          const p = JSON.parse(host.ZoneParts(String(tz), +(d || new Date())));
          const out = [
            { type: 'month', value: String(p.month) }, { type: 'literal', value: '/' },
            { type: 'day', value: String(p.day) }, { type: 'literal', value: '/' },
            { type: 'year', value: String(p.year) }, { type: 'literal', value: ', ' },
            { type: 'hour', value: String(p.hour) }, { type: 'literal', value: ':' },
            { type: 'minute', value: String(p.minute) }, { type: 'literal', value: ':' },
            { type: 'second', value: String(p.second) },
          ];
          if (o.timeZoneName) out.push({ type: 'literal', value: ' ' }, { type: 'timeZoneName', value: p.abbr });
          return out;
        },
        format(d) { return this.formatToParts(d).map((x) => x.value).join(''); },
        resolvedOptions() { return { timeZone: tz || host.LocalZone(), locale: 'en-US' }; },
      };
    };
    g.Intl = Object.assign({}, g.Intl || {}, { DateTimeFormat: DTF });
  }

  let data = { snippets: [], folders: [], settings: {} };
  let lookup = () => null;

  function load(json) {
    const d = JSON.parse(json);
    data = { snippets: d.snippets || [], folders: d.folders || [], settings: d.settings || {} };
    lookup = SH.core.makeLookup(data.snippets, !!data.settings.caseSensitive);
    return data.snippets.length;
  }

  const resolve = (s) => (s ? SH.core.resolveVariant(s, '') : null);

  function ctxFrom(o) {
    return {
      getSnippet: (name) => resolve(lookup(name)),
      getClipboard: () => o.clipboard || '',
      getClipboardAt: (n) => (o.clips && o.clips[n - 1]) || '',
      getField: () => null,
      me: Object.assign({}, data.settings.me || {}, o.me || {}),
      holidays: data.settings.holidays || [],
      snBase: data.settings.snBase || '',
      nextCounter: (name, start) => host.NextCounter(String(name), start == null ? 1 : +start),
      url: '',
      title: o.title || '',
      form: o.form || undefined,
      html: !!o.html,
    };
  }

  /** The snippet to use for an abbreviation (name) or id, as JSON, or "" when there is none. */
  function find(name) {
    const s = resolve(lookup(name));
    return s ? JSON.stringify(s) : '';
  }

  function byId(id) {
    const s = data.snippets.find((x) => x.id === id);
    return s ? JSON.stringify(resolve(s)) : '';
  }

  /** The fill-in fields a snippet asks for, as JSON. */
  function fields(id, formatted) {
    const s = resolve(data.snippets.find((x) => x.id === id));
    if (!s) return '[]';
    const src = formatted && s.html ? s.html : (s.markdown && formatted ? SH.core.markdownToHtml(s.body) : s.body);
    return JSON.stringify(SH.core.parseForm(src, (n) => resolve(lookup(n))));
  }

  /**
   * Expands a snippet. Returns a promise of JSON: { parts: [text, text…] (split by [[%tab]]),
   * html (when formatted), caret (characters from the end, or -1) }.
   */
  async function expand(id, optsJson) {
    const o = JSON.parse(optsJson || '{}');
    let s = resolve(data.snippets.find((x) => x.id === id));
    if (!s) return JSON.stringify({ error: 'missing' });
    if (s.markdown && !s.html && o.formatted) s = Object.assign({}, s, { html: SH.core.markdownToHtml(s.body) });
    const core = SH.core;
    const clean = (t) => {
      // Desktop has no page fields to fill: keep the typed text, Tab for [[%tab]], drop %set/%click/%wait.
      if (!t.includes(core.ACTION)) return t;
      return core.actionSteps(t).filter((x) => x.type === 'text').map((x) => x.value).join('');
    };
    const plain = await core.expandBody(s.body, ctxFrom(Object.assign({}, o, { html: false })));
    const text = clean(plain.text);
    const parts = text.split(core.TAB_MARK);
    const last = parts[parts.length - 1];
    const caret = parts.length === 1 && plain.caret != null && plain.caret >= 0 ? text.length - plain.caret : -1;
    let html = '';
    if (s.html && o.formatted) {
      const h = await core.expandBody(s.html, ctxFrom(Object.assign({}, o, { html: true })));
      html = clean(h.text).split(core.CARET_MARK).join('').split(core.TAB_MARK).join('');
    }
    return JSON.stringify({ parts, html, caret: caret >= 0 && caret <= last.length ? caret : -1, name: s.name });
  }

  /** All snippets for the list and picker (private ones keep their text hidden). */
  function list() {
    const hide = (s) => s.private && data.settings.pinHash;
    return JSON.stringify(data.snippets.map((s) => ({
      id: s.id, name: s.name, folderId: s.folderId || '', favorite: !!s.favorite, auto: !!s.autoExpand,
      formatted: !!s.html, active: core().isActive(s), tags: s.tags || [], color: s.color || '',
      preview: hide(s) ? '••••••' : core().humanize(s.body, lookup).slice(0, 400),
      private: !!hide(s),
    })));
  }
  const core = () => SH.core;

  function folders() { return JSON.stringify(data.folders.map((f) => ({ id: f.id, name: f.name, parentId: f.parentId || '' }))); }
  function settings() { return JSON.stringify(data.settings); }

  function preview(body) { return core().humanize(String(body || ''), lookup); }

  g.SHDesk = { load, find, byId, fields, expand, list, folders, settings, preview };
})(typeof globalThis !== 'undefined' ? globalThis : this);
