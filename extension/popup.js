// Hallow Keys popup: the logins for this site (titles and usernames only); a click fills that one. Also asks about a login to save.
// v1.5: cards and addresses (https pages), the login picked on a username page first, and two switches (suggestions under fields,
// fill a card's security code with the card).
// v1.9 (Hallow Keys 2.22): "Scan QR code on this page" - Hallow Keys reads the site's 2FA setup QR code from a picture of this tab and,
// after you pick the login here, keeps the key in it; this popup only shows titles, usernames and the current code (and can Fill it).
// v1.10 (Hallow Keys 2.23): learn as you go - "Add example.com to <title>?" for a login without a website that this https page looks like,
// or that you just signed in with: Add / Not now / Never for this login. Nothing changes without your click; Hallow Keys checks it again.
// v1.11 (Hallow Keys 2.32): "For this site" with each login's site icon / built-in logo (else a coloured letter), and "Search all logins"
// (Hallow Keys 2.30+): a result saved for this site fills; another site's opens in Hallow Keys.
'use strict';
const $ = id => document.getElementById(id);
function send(m) { return new Promise(r => chrome.runtime.sendMessage(m, r)); }
function el(tag, cls, t) { const e = document.createElement(tag); if (cls) e.className = cls; if (t !== undefined) e.textContent = t; return e; }
// v1.11: a login's picture - the icon Hallow Keys sent (data:image/png only) or a letter tile in a colour from its site's name
const TILE = ['#C8414B', '#D9822B', '#C9A227', '#3FA34D', '#2E9E8F', '#2F80C8', '#5B5FC7', '#8E4EC6', '#C2408F', '#7A6A58'];
function tile(it) {
  const s = el('span', 'ic');
  if (typeof it.icon === 'string' && /^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(it.icon) && it.icon.length <= 12000) { const im = el('img'); im.alt = ''; im.src = it.icon; s.appendChild(im); s.dataset.icon = it.iconKind === 'logo' ? 'logo' : 'site'; return s; }
  const key = String(it.site || it.title || '?').toLowerCase(); let h = 0; for (const ch of key) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
  s.style.background = TILE[h % TILE.length]; s.textContent = (String(it.title || it.site || '?').trim().match(/[\p{L}\p{N}]/u) || ['?'])[0].toUpperCase(); s.dataset.icon = 'letter';
  return s;
}
function loginRow(tab, it, sub, say, other) {
  const row = el('div', 'row'); const b = el('button', 'item');
  b.appendChild(tile(it)); const t = el('span', 'tx'); t.appendChild(el('b', null, it.title)); t.appendChild(el('small', null, sub)); b.appendChild(t);
  b.onclick = other ? async () => { await send({ type: 'popup-show', tabId: tab.id, id: it.id }); window.close(); }
    : async () => { const f = await send({ type: 'popup-fill', tabId: tab.id, id: it.id }); if (f && f.ok) window.close(); else say((f && f.msg) || 'Couldn\'t fill'); };
  if (other) b.title = 'Saved for ' + (it.site || 'another site') + ' - opens it in Hallow Keys';
  row.appendChild(b);
  if (it.totp && !other) {   // v1.3: fill only the 2FA code (for the page that asks for it after you sign in)
    const c = el('button', 'btn code', '2FA'); c.title = 'Fill the 2FA code';
    c.onclick = async () => { const f = await send({ type: 'popup-totp', tabId: tab.id, id: it.id }); if (f && f.ok) window.close(); else say((f && f.msg) || 'Couldn\'t fill the code'); };
    row.appendChild(c);
  }
  return row;
}
(async () => {
  const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
  let url = tab && tab.url; let host = ''; let https = false;
  try { const u = new URL(url); if (u.protocol !== 'https:' && u.protocol !== 'http:') url = null; host = u.host; https = u.protocol === 'https:'; } catch (e) { url = null; }
  $('host').textContent = url ? host : 'Not a web page';
  settings();
  // a login waiting to be saved
  const p = await send({ type: 'popup-pending', tabId: tab.id });
  let learnShown = false;
  if (p && p.nosite) { learnBox(tab, p.nosite, p); learnShown = true; }   // v1.10: you signed in with a login that has no website
  else if (p) {
    const box = el('div', 'save');
    box.appendChild(el('div', null, (p.state === 'update' ? 'Update the password for ' : p.signup ? 'Save your new login for ' : 'Save a login for ') + p.host + '?'));
    box.appendChild(el('small', null, p.username || '(no username)'));
    const yes = el('button', 'btn go', p.state === 'update' ? 'Update' : 'Save');
    const no = el('button', 'btn', 'Not now');
    yes.onclick = async () => { const r = await send({ type: 'popup-save', tabId: tab.id, save: true }); box.replaceChildren(el('div', null, r && r.ok ? 'Saved in Hallow Keys.' : (r && r.msg) || 'Couldn\'t save - is Hallow Keys unlocked?')); };
    no.onclick = async () => { await send({ type: 'popup-save', tabId: tab.id, save: false }); box.remove(); };
    box.appendChild(document.createElement('br')); box.appendChild(yes); box.appendChild(no); $('save').appendChild(box);
  }
  if (!url) return;
  const r = await send({ type: 'popup-match', tabId: tab.id, url: url });
  const list = $('list');
  if (!r || r.running === false) { list.appendChild(el('div', 'msg', (r && r.msg) || 'Hallow Keys isn\'t running.')); const b = el('button', 'btn go', 'Open Hallow Keys'); b.style.margin = '0 14px 12px'; b.onclick = () => send({ type: 'popup-open' }); list.appendChild(b); return; }
  if (r.locked) { list.appendChild(el('div', 'msg', 'Hallow Keys is locked.')); const b = el('button', 'btn go', 'Unlock it'); b.style.margin = '0 14px 12px'; b.onclick = () => { send({ type: 'popup-open' }); window.close(); }; list.appendChild(b); return; }
  if (!r.ok) { list.appendChild(el('div', 'msg', r.msg || 'Something went wrong.')); return; }
  if (r.nosite && !learnShown && https) learnBox(tab, r.nosite, null);   // v1.10: a login without a website that looks like this page
  const say = t => { const m = el('div', 'msg', t); list.prepend(m); };
  const items = r.remembered ? r.items.slice().sort((a, b) => (b.id === r.remembered) - (a.id === r.remembered)) : r.items;
  searchBox(tab, list, say);   // v1.11
  const mine = el('div', 'mine'); list.appendChild(mine);
  mine.appendChild(el('div', 'sec', 'For this site'));
  if (!items.length) mine.appendChild(el('div', 'msg', 'No logins for this site.'));
  for (const it of items) mine.appendChild(loginRow(tab, it, (it.id === r.remembered ? 'Continue as ' : '') + (it.username || ''), say, false));
  // v1.9: a site's 2FA setup QR code into its login (https pages)
  if (https) list.appendChild(scanButton(tab));
  // v1.5: cards and addresses - any https page
  if (!https) return;
  for (const kind of ['card', 'identity']) {
    const k = await send({ type: 'popup-match', tabId: tab.id, url: url, kind: kind });
    if (!k || !k.ok || !k.items.length) continue;
    list.appendChild(el('div', 'sec', kind === 'card' ? 'Cards' : 'Addresses'));
    for (const it of k.items) {
      const row = el('div', 'row'); const b = el('button', 'item');
      b.appendChild(el('b', null, it.title)); b.appendChild(el('small', null, it.sub || ''));
      b.onclick = async () => {
        const f = await send({ type: kind === 'card' ? 'popup-card' : 'popup-identity', tabId: tab.id, id: it.id });
        if (f && f.ok && f.needCvc) {   // the security code: a second click
          const c = el('button', 'btn go code', 'Fill security code');
          c.onclick = async () => { const g = await send({ type: 'popup-card', tabId: tab.id, id: it.id, cvc: true }); if (g && g.ok) window.close(); else say((g && g.msg) || 'Couldn\'t fill the security code'); };
          row.appendChild(c); say('Card filled - click Fill security code to add the code too.'); return;
        }
        if (f && f.ok) window.close(); else say((f && f.msg) || 'Couldn\'t fill');
      };
      row.appendChild(b); list.appendChild(row);
    }
  }
})();
// v1.11: "Search all logins" - Hallow Keys' search (titles, usernames, websites; never a secret). This site's results fill, others open in Keys.
function searchBox(tab, list, say) {
  const box = el('input', 'search'); box.type = 'search'; box.placeholder = 'Search all logins'; box.setAttribute('aria-label', 'Search all logins');
  const out = el('div', 'found'); list.appendChild(box); list.appendChild(out);
  let seq = 0, timer = 0;
  box.oninput = () => {
    clearTimeout(timer); const q = box.value.trim(); const mine = list.querySelector('.mine');
    if (!q) { out.replaceChildren(); if (mine) mine.style.display = ''; return; }
    timer = setTimeout(async () => {
      const my = ++seq; const r = await send({ type: 'popup-search', tabId: tab.id, q: q });
      if (my !== seq) return;
      out.replaceChildren(); if (mine) mine.style.display = 'none';
      if (!r || !r.ok) { out.appendChild(el('div', 'msg', (r && r.msg) || (r && r.locked ? 'Hallow Keys is locked.' : 'Update Hallow Keys to 2.30 to search all logins.'))); return; }
      const here = (r.items || []).filter(i => i.forPage), other = (r.items || []).filter(i => !i.forPage);
      if (!here.length && !other.length) { out.appendChild(el('div', 'msg', 'No logins found.')); return; }
      if (here.length) { out.appendChild(el('div', 'sec', 'For this site')); for (const it of here) out.appendChild(loginRow(tab, it, it.username || '', say, false)); }
      if (other.length) { out.appendChild(el('div', 'sec', 'Other logins')); for (const it of other) out.appendChild(loginRow(tab, it, (it.username ? it.username + ' · ' : '') + (it.site || ''), say, true)); }
    }, 180);
  };
}
// v1.5 settings: kept in this browser (chrome.storage.local)
function settings() {
  chrome.storage.local.get({ inline: true, cvcWithCard: false }, s => {
    const box = $('opts');
    const sw = (label, key, val) => { const l = el('label', 'opt'); const c = el('input'); c.type = 'checkbox'; c.checked = val; c.onchange = () => chrome.storage.local.set({ [key]: c.checked }); l.appendChild(c); l.appendChild(el('span', null, label)); box.appendChild(l); };
    sw('Show suggestions under fields', 'inline', s.inline !== false);
    sw('Fill a card\'s security code with the card', 'cvcWithCard', !!s.cvcWithCard);
  });
}

// ---- v1.9 "Scan QR code on this page": Hallow Keys reads the QR code and keeps the key; here you pick the login, then see the code
const SVG = 'http://www.w3.org/2000/svg';
function qrGlyph(size) {   // a small QR-code mark (three corner squares and a few modules)
  const s = document.createElementNS(SVG, 'svg'); s.setAttribute('viewBox', '0 0 16 16'); s.setAttribute('width', size); s.setAttribute('height', size);
  const p = document.createElementNS(SVG, 'path');
  p.setAttribute('d', 'M1 1h6v6H1zM2.5 2.5v3h3v-3zM9 1h6v6H9zM10.5 2.5v3h3v-3zM1 9h6v6H1zM2.5 10.5v3h3v-3zM9 9h2v2H9zM12 9h3v2h-3zM9 12h2v3H9zM12 12h3v3h-3z');
  p.setAttribute('fill-rule', 'evenodd'); s.appendChild(p); return s;
}
function scanButton(tab) {
  const b = el('button', 'ghost'); b.id = 'scanbtn'; b.appendChild(qrGlyph(16));
  const t = el('span'); t.appendChild(el('span', null, 'Scan QR code on this page')); t.appendChild(el('small', null, 'Adds this site\'s 2FA setup code to its login')); b.appendChild(t);
  b.onclick = () => startScan(tab);
  return b;
}
function scanBox() { const box = $('scan'); box.className = 'scan'; box.replaceChildren(); return box; }
function scanClose() { const box = $('scan'); box.className = ''; box.replaceChildren(); }
function buttons(box, list) { const row = el('div'); for (const [label, cls, fn] of list) { const b = el('button', 'btn' + (cls ? ' ' + cls : ''), label); b.onclick = fn; row.appendChild(b); } box.appendChild(row); return row; }
async function startScan(tab) {
  let box = scanBox(); box.appendChild(el('div', 's', 'Looking for a 2FA QR code on this page...'));
  const r = await send({ type: 'popup-scan', tabId: tab.id });
  box = scanBox();
  if (!r || r.running === false) { box.appendChild(el('div', 't', 'Hallow Keys isn\'t running')); box.appendChild(el('div', 's', (r && r.msg) || '')); buttons(box, [['Open Hallow Keys', 'go', () => send({ type: 'popup-open' })]]); return; }
  if (r.locked) { box.appendChild(el('div', 't', 'Hallow Keys is locked')); box.appendChild(el('div', 's', 'Unlock it, then scan again.')); buttons(box, [['Unlock it', 'go', () => { send({ type: 'popup-open' }); window.close(); }], ['Not now', '', scanClose]]); return; }
  if (!r.ok) { box.appendChild(el('div', 't', r.noCode ? 'No 2FA code here' : 'Couldn\'t scan')); box.appendChild(el('div', 's', r.msg || 'Something went wrong.')); buttons(box, [['Try again', 'go', () => startScan(tab)], ['Close', '', scanClose]]); return; }
  scanPrompt(tab, r);
}
function scanPrompt(tab, r) {
  const items = r.items || []; const who = [r.issuer, r.account].filter(Boolean).join(' · ');
  let pick = items.length ? items[0].id : 'new'; const single = items.length === 1;
  const draw = () => {
    const box = scanBox(); const it = items.find(i => i.id === pick);
    box.appendChild(el('div', 't', pick === 'new' ? (items.length ? 'Save as a new login?' : 'No login for ' + (r.site || r.host) + ' yet') : single ? 'Add 2FA to ' + it.title + '?' : 'Which login is this 2FA code for?'));
    box.appendChild(el('div', 's', 'Found a 2FA setup code' + (who ? ' for ' + who : '') + '.'));
    const choice = (id, title, sub) => { const b = el('button', 'pick' + (pick === id ? ' on' : '')); b.appendChild(el('b', null, title)); if (sub) b.appendChild(el('small', null, sub)); b.onclick = () => { pick = id; draw(); }; box.appendChild(b); };
    if (!single || pick === 'new') { for (const i of items) choice(i.id, i.title, i.username); choice('new', 'New login: ' + (r.newTitle || r.site), r.account || 'for ' + (r.site || r.host)); }
    else choice(it.id, it.title, it.username);
    if (it && it.same) box.appendChild(el('div', 'warn', 'This login already has this 2FA key.'));
    else if (it && it.hasTotp) box.appendChild(el('div', 'warn', 'This login already has a different 2FA key. Replacing it keeps the old one in the login as "Old 2FA key".'));
    const go = it && it.hasTotp && !it.same ? 'Replace 2FA key' : it && it.same ? 'Show the code' : pick === 'new' ? 'Save login with 2FA' : 'Add 2FA';
    buttons(box, [[go, 'go', () => scanSave(tab, r, pick, !!(it && it.hasTotp && !it.same))], ['Not now', '', () => { send({ type: 'popup-scan-cancel', tabId: tab.id, token: r.token }); scanClose(); }]]);
    if (single && pick !== 'new') { const l = el('button', 'link', 'Save as a new login instead'); l.onclick = () => { pick = 'new'; draw(); }; box.appendChild(l); }
  };
  draw();
}
async function scanSave(tab, r, pick, replace) {
  const q = { type: 'popup-scan-save', tabId: tab.id, token: r.token };
  if (pick === 'new') { q.create = true; q.title = r.newTitle || ''; } else q.id = pick;
  if (replace) q.replace = true;
  const s = await send(q);
  if (!s || !s.ok) { const box = scanBox(); box.appendChild(el('div', 't', 'Not saved')); box.appendChild(el('div', 's', (s && s.msg) || 'Couldn\'t save - is Hallow Keys unlocked?')); buttons(box, [['Scan again', 'go', () => startScan(tab)], ['Close', '', scanClose]]); return; }
  scanDone(tab, s);
}
function spaced(c) { c = c || ''; return c.length === 6 ? c.slice(0, 3) + ' ' + c.slice(3) : c.length === 8 ? c.slice(0, 4) + ' ' + c.slice(4) : c; }
function scanDone(tab, s) {
  const box = scanBox();
  box.appendChild(el('div', 't', s.state === 'created' ? 'Saved ' + s.title + ' with 2FA' : s.state === 'same' ? s.title + ' already had this 2FA key' : '2FA added to ' + s.title));
  box.appendChild(el('div', 's', 'Type this code into the site\'s "enter the code" box:'));
  const code = el('div', 'code6', spaced(s.totp)); box.appendChild(code);
  const left = el('div', 's'); box.appendChild(left);
  let n = s.left || 30;
  const tick = async () => {
    if (!document.body.contains(code)) return;
    n--; if (n <= 0) { const c = await send({ type: 'popup-code', tabId: tab.id, id: s.id }); if (c && c.ok) { code.textContent = spaced(c.totp); n = c.left || 30; } else n = 30; }
    left.textContent = 'New code in ' + n + ' s'; setTimeout(tick, 1000);
  };
  left.textContent = 'New code in ' + n + ' s'; setTimeout(tick, 1000);
  const row = buttons(box, [['Fill it', 'go', async () => { const f = await send({ type: 'popup-totp', tabId: tab.id, id: s.id }); if (f && f.ok) window.close(); else left.textContent = (f && f.msg) || 'No 2FA code box found on this page - type the code instead.'; }], ['Done', '', scanClose]]);
  row.firstChild.title = 'Fill the code into this page\'s 2FA box';
}

// ---- v1.10 learn as you go: "Add example.com to <title>?" (pending = from a sign-in on this tab, with what was waiting to be saved)
function learnBox(tab, ns, pending) {
  const box = $('learn'); box.className = 'scan'; box.replaceChildren();
  const act = action => send({ type: 'popup-add-website', tabId: tab.id, id: ns.id, action: action, pending: !!pending });
  box.appendChild(el('div', 't', 'Add ' + ns.site + ' to ' + ns.title + '?'));
  box.appendChild(el('div', 's', (ns.username ? ns.username + ' · ' : '') + (pending ? 'You signed in with this login\'s password. It has no website yet, so Hallow Keys can\'t fill it here.' : 'This login has no website yet, so it doesn\'t fill here.' + (ns.why ? ' ' + ns.why + '.' : ''))));
  const row = buttons(box, [
    ['Add', 'go', async () => {
      const r = await act('add');
      box.replaceChildren();
      if (!r || !r.ok) { box.appendChild(el('div', 't', r && r.locked ? 'Hallow Keys is locked' : 'Not added')); box.appendChild(el('div', 's', (r && r.msg) || 'Couldn\'t add it - is Hallow Keys unlocked?')); buttons(box, [['Close', '', () => { box.className = ''; box.replaceChildren(); }]]); return; }
      box.appendChild(el('div', 't', 'Added ' + r.site + ' to ' + r.title));
      box.appendChild(el('div', 's', 'It fills on this site from now on.'));
      buttons(box, [['Fill it', 'go', async () => { const f = await send({ type: 'popup-fill', tabId: tab.id, id: r.id }); if (f && f.ok) window.close(); else box.lastChild.previousSibling.textContent = (f && f.msg) || 'No login form found on this page.'; }], ['Done', '', () => { box.className = ''; box.replaceChildren(); }]]);
    }],
    ['Not now', '', async () => { await act('later'); box.className = ''; box.replaceChildren(); }]]);
  row.firstChild.title = 'Saves ' + ns.site + ' as this login\'s website (in Hallow Keys)';
  const never = el('button', 'link', 'Never for this login'); never.onclick = async () => { await act('never'); box.replaceChildren(el('div', 's', 'Hallow Keys won\'t ask about ' + ns.title + ' again.')); }; const links = el('div', 'links'); links.appendChild(never); box.appendChild(links);
  if (pending && (pending.state === 'new' || pending.state === 'update')) {
    const other = el('button', 'link', 'Save as a new login instead');
    other.onclick = async () => { const r = await send({ type: 'popup-save', tabId: tab.id, save: true }); box.replaceChildren(el('div', 's', r && r.ok ? 'Saved in Hallow Keys.' : (r && r.msg) || 'Couldn\'t save - is Hallow Keys unlocked?')); };
    links.appendChild(other);
  }
}
