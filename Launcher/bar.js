// Runs only in the launcher's isolated world. No page content or messages leave it.
(() => {
  const uuid = /[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}/ig;
  const ids = text => text?.match(uuid) || [];
  function turns() {
    const result = [];
    for (const root of document.querySelectorAll('.thread-scroll-container')) {
      const thread = node => ids(node.querySelector('[data-response-annotation-conversation]')?.getAttribute('data-response-annotation-conversation'))[0];
      const fallback = thread(root) || ids(location.pathname).at(-1);
      for (const el of root.querySelectorAll('[data-turn-key]')) {
        const sid = thread(el) || fallback;
        const keys = ids(el.dataset.turnKey);
        for (const node of el.querySelectorAll('[data-content-search-unit-key]')) {
          const id = ids(node.dataset.contentSearchUnitKey)[0];
          if (id && !keys.includes(id)) keys.push(id);
        }
        result.push({el, sid, keys});
      }
    }
    return result;
  }
  globalThis.meterQuery = () => turns().filter(t => t.sid && t.keys.length).map(t => [t.sid,...t.keys]);
  const compact = new Intl.NumberFormat('en-US', {notation:'compact', maximumSignificantDigits:3});
  function duration(ms) {
    if (ms < 59950) return Number((ms / 1000).toFixed(1)) + 's';
    const seconds = Math.round(ms / 1000);
    const minutes = Math.floor(seconds / 60);
    return [Math.floor(minutes / 60) + 'h', minutes % 60 + 'm', seconds % 60 + 's']
      .filter(part => !part.startsWith('0')).join(' ');
  }
  function render(bar, [model, effort, ms, input, cached, output, detail]) {
    bar.title = detail;
    bar.replaceChildren();
    const add = (text, style = '') => {
      const span = document.createElement('span');
      span.textContent = text;
      span.style.cssText = 'white-space:nowrap;' + style;
      bar.append(span);
      return span;
    };
    const name = model.replace(/^gpt-(?=\d)/i, '').replace(/-/g, ' ').replace(/\b[a-z]/g, c => c.toUpperCase());
    add(name, 'font-weight:600;opacity:.86');
    if (effort) add(effort === 'xhigh' ? 'XHigh' : effort[0].toUpperCase() + effort.slice(1),
      'font-size:11px;padding:0 6px;border-radius:5px;background:color-mix(in srgb,currentColor 8%,transparent);opacity:.78');
    const metrics = ms ? [(output * 1000 / ms).toFixed(1) + ' tok/s', duration(ms)] : [];
    metrics.push(compact.format(input + output) + ' Tokens');
    add(metrics.join('  ·  '), 'opacity:.69;white-space:pre-wrap');
    const rate = input ? Math.round(1000 * cached / input) / 10 : null;
    const color = rate === null ? '#94a3b8' : rate >= 90 ? '#16b981' : rate >= 60 ? '#e49a26' : '#e56a67';
    const cache = add('缓存 ' + (rate === null ? '—' : rate + '%'),
      'display:inline-flex;align-items:center;gap:5px;font-weight:500;opacity:.86');
    const dot = document.createElement('i');
    dot.style.cssText = 'width:6px;height:6px;border-radius:50%;background:' + color;
    cache.prepend(dot);
  }
  globalThis.meterPaint = rows => {
    for (const {el,sid,keys} of turns()) {
      const id = keys.find(k => Object.hasOwn(rows, sid + '/' + k));
      let bar = el.querySelector(':scope > [data-local-codex-meter]');
      if (!id) { bar?.remove(); continue; }
      const row = rows[sid + '/' + id];
      if (bar && bar.title === row[6]) continue;
      if (!bar) {
        bar = document.createElement('div');
        bar.dataset.localCodexMeter = '';
        bar.style.cssText = 'display:flex;align-items:center;justify-content:flex-end;flex-wrap:wrap;gap:4px 10px;font:12px/18px system-ui;color:inherit;font-variant-numeric:tabular-nums;margin:6px 0 8px;text-align:right';
        el.append(bar);
      }
      render(bar, row);
    }
  };
})()
