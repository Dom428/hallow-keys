// Hallow Keys extension - background. Talks to Hallow Keys on this PC through native messaging (com.hallow.keys).
// Rules: fills only after you pick something (suggestions, key icon, popup), only into the page the login matches (checked here and
// again in the app), only the top frame or frames with the same origin. Cards and addresses only on https pages. Passwords waiting
// to be saved stay in memory (storage.session) until you decide.
// v1.5: cards and addresses; two-step sign-ins (the login you picked on the username page is offered first on the password page
// for 5 minutes, in that tab); the 2FA code filled on the next page after a password fill (same site, same tab, within 2 minutes,
// once); sign-up forms offered for saving.
// v1.6: passkeys - the prompt in the page (webauthn-bridge.js) asks for pk-list / pk-get / pk-create after a real click; they go to the
// app with the address of the frame that asked (never what the page says about itself), https only, top page or same-origin frames.
// v1.8 (Hallow Keys 2.16): Hallow Keys decides what may be filled and saved (Autofill and autosave) and answers "off" for the rest;
// Instant login - the app marks a fill "submit" only for an allowed login on its own https site; the page script checks the page too.
// v1.9 (Hallow Keys 2.22): Scan QR code on this page - see scanQr below.
// v1.10 (Hallow Keys 2.23): learn as you go - a login without a website that this https page looks like (asked for by the popup only),
// or that you just signed in with (top page only), is offered in the popup: "Add example.com to <title>?" - see addWebsite below.
// v1.11 (Hallow Keys 2.32): the 2FA code after a password fill also in a frame of the same site (https, the same registrable domain - never a
// local device's frame) and on a sibling subdomain; a code with under 5 seconds left waits for the next one; "Fill 2FA codes automatically"
// off in Hallow Keys = a one-click suggestion under the 2FA box instead; a local device's plain http page only after you allowed it once in
// Hallow Keys' own window ("allow-local"). Site icons / built-in logos in the suggestions and the popup (icons:true; data:image/png only).
// "Use a masked email (Hallow Email)" under a sign-up form's email box ("masked-new", top page only). "Open and fill" from Hallow Keys:
// the first sign-in page of that site asks "open-fill" (top page only) and fills that login.
'use strict';
const HOST = 'com.hallow.keys';
const REMEMBER_MS = 5 * 60 * 1000, TOTP_NEXT_MS = 2 * 60 * 1000, MIN_LEFT = 5;
const T = { delay: ms => new Promise(r => setTimeout(r, ms)) };   // tests make the wait for a fresh code short
// a long question (masked-new waits up to 90 s for you in Hallow Email): an open port keeps the background alive while it waits
function askLong(msg) {
  if (!chrome.runtime.connectNative) return ask(msg);
  return new Promise(resolve => {
    let port, done = false;
    const end = r => { if (done) return; done = true; try { port.disconnect(); } catch (e) { } resolve(r); };
    try { port = chrome.runtime.connectNative(HOST); } catch (e) { return resolve({ ok: false, running: false, msg: 'Hallow Keys isn\'t connected to this browser' }); }
    port.onMessage.addListener(r => end(r || { ok: false }));
    port.onDisconnect.addListener(() => { void (chrome.runtime.lastError); end({ ok: false, running: false, msg: 'Hallow Keys isn\'t connected to this browser - open Hallow Keys > Browser and click Connect browsers.' }); });
    port.postMessage(msg);
  });
}

function ask(msg) {
  return new Promise(resolve => {
    try {
      chrome.runtime.sendNativeMessage(HOST, msg, reply => {
        if (chrome.runtime.lastError) resolve({ ok: false, running: false, msg: 'Hallow Keys isn\'t connected to this browser - open Hallow Keys > Browser and click Connect browsers.' });
        else resolve(reply || { ok: false });
      });
    } catch (e) { resolve({ ok: false, msg: String(e) }); }
  });
}
function originOf(u) { try { const x = new URL(u); return (x.protocol === 'https:' || x.protocol === 'http:') ? x.origin : null; } catch (e) { return null; } }
function isHttps(u) { try { return new URL(u).protocol === 'https:'; } catch (e) { return false; } }
// "accounts.example.co.uk" -> "example.co.uk" (a hint for the UI only - the app checks sites with its own, stricter rules)
const MULTI = new Set(['co.uk', 'org.uk', 'ac.uk', 'gov.uk', 'com.au', 'net.au', 'org.au', 'co.nz', 'co.jp', 'co.kr', 'com.br', 'com.mx', 'co.in', 'co.za', 'com.cn', 'com.tr', 'github.io']);
function siteOf(u) { try { const h = new URL(u).hostname; if (isLan(h)) return new URL(u).host; const p = h.split('.'); if (p.length <= 2) return h; const two = p.slice(-2).join('.'); return MULTI.has(two) && p.length >= 3 ? p.slice(-3).join('.') : two; } catch (e) { return null; } }
// v1.11: a device on your own network (an IP address, a single-label name, .local / .lan / .home.arpa, a UGREEN name): its own "site" (host:port)
function isLan(h) { h = (h || '').toLowerCase(); return /^[\d.]+$/.test(h) || h.startsWith('[') || !h.includes('.') || /\.(local|lan|home\.arpa|internal|localdomain|fritz\.box)$/.test(h) || h === 'ug.link' || h.endsWith('.ug.link') || h.startsWith('ugnas'); }
// v1.11: a frame that may get a 2FA code: https, on the same site as the top page (never a local device's frame of another origin)
function sameSiteFrame(frameUrl, topUrl) {
  try { const a = new URL(frameUrl), b = new URL(topUrl); if (a.protocol !== 'https:' || b.protocol !== 'https:') return false; if (a.origin === b.origin) return true; if (isLan(a.hostname) || isLan(b.hostname)) return false; return siteOf(frameUrl) === siteOf(topUrl) && siteOf(topUrl).includes('.'); } catch (e) { return false; }
}
const iconOk = s => typeof s === 'string' && s.length <= 12000 && /^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(s);
const store = {
  async get(k) { const s = await chrome.storage.session.get(k); return s[k]; },
  set(k, v) { return chrome.storage.session.set({ [k]: v }); },
  remove(k) { return chrome.storage.session.remove(k); }
};
function to(tabId, msg, frameId) { return Promise.resolve(chrome.tabs.sendMessage(tabId, msg, frameId === undefined ? undefined : { frameId: frameId })).catch(() => null); }

// fill: ask the app for this login on this tab's page, then hand it to the frames whose origin is the top page's origin
async function fill(tab, id, frameId) {
  const url = tab && tab.url; const origin = originOf(url);
  if (!origin) return { ok: false, msg: 'Not a web page' };
  const r = await ask({ type: 'fill', id: id, url: url });
  if (!r.ok) return r;
  const res = await to(tab.id, { type: 'hk-fill', origin: origin, username: r.username, password: r.password, totp: r.totp, submit: r.submit === true && isHttps(url) }, frameId);
  const done = res && res.filled ? res.filled : 0;
  const hadTotp = !!r.totp; r.password = null; r.username = null; r.totp = null;
  if (done > 0) {
    await store.set('remember-' + tab.id, { id: id, site: siteOf(url), until: Date.now() + REMEMBER_MS });   // two-step sign-ins
    if (hadTotp && !(res && res.totp)) await store.set('totpnext-' + tab.id, { id: id, url: url, until: Date.now() + TOTP_NEXT_MS });
    else await store.remove('totpnext-' + tab.id);
  }
  return { ok: done > 0, submitted: !!(res && res.submitted), msg: done > 0 ? (res && res.submitted ? 'Filled and signed in' : 'Filled') : 'No login form found on this page' };
}

// v1.3: just the 2FA code of one login, into the page's 2FA box (same checks as a fill). sameSiteAs: v1.5's code after a password fill.
// v1.11: opt.frameUrl = a frame of the same site (the code goes there, Hallow Keys checks it); opt.auto = filled by itself; under 5 s left = the next code
async function fillTotp(tab, id, frameId, sameSiteAs, opt) {
  opt = opt || {};
  const url = opt.frameUrl || (tab && tab.url); const origin = originOf(url);
  if (!origin) return { ok: false, msg: 'Not a web page' };
  const q = { type: 'totp', id: id, url: url }; if (sameSiteAs) q.sameSiteAs = sameSiteAs; if (opt.auto) q.auto = true; if (opt.frameUrl) q.frameOf = tab.url;
  let r = await ask(q);
  if (!r.ok) return r;
  if (typeof r.left === 'number' && r.left < MIN_LEFT) { r.totp = null; await T.delay(r.left * 1000 + 600); r = await ask(q); if (!r.ok) return r; }
  const res = await to(tab.id, { type: 'hk-fill-totp', origin: origin, totp: r.totp }, frameId);
  const done = res && res.filled ? res.filled : 0;
  r.totp = null;
  return { ok: done > 0, msg: done > 0 ? 'Filled the 2FA code' : 'No 2FA code box found on this page' };
}

// v1.5: a card (any https page - cards aren't tied to a site). The security code only on the second click (cvc) or with the setting on
async function fillCard(tab, id, frameId, cvcClick) {
  const url = tab && tab.url; const origin = originOf(url);
  if (!origin || !isHttps(url)) return { ok: false, msg: 'Cards are only filled on secure (https) pages' };
  const s = await chrome.storage.local.get({ cvcWithCard: false });
  const r = await ask({ type: 'card', id: id, url: url, cvc: !!(cvcClick || s.cvcWithCard) });
  if (!r.ok) return r;
  const card = { holder: r.holder, number: r.number, expMonth: r.expMonth, expYear: r.expYear, cvc: r.cvc || null };
  const res = await to(tab.id, { type: 'hk-fill-card', origin: origin, card: card, onlyCvc: !!cvcClick }, frameId);
  card.number = null; card.cvc = null; r.number = null; r.cvc = null;
  const done = res && res.filled ? res.filled : 0;
  return { ok: done > 0, needCvc: !!(res && res.needCvc && r.hasCvc), msg: done > 0 ? (cvcClick ? 'Filled the security code' : 'Filled the card') : 'No card form found on this page' };
}
async function fillIdentity(tab, id, frameId) {
  const url = tab && tab.url; const origin = originOf(url);
  if (!origin || !isHttps(url)) return { ok: false, msg: 'Addresses are only filled on secure (https) pages' };
  const r = await ask({ type: 'identity', id: id, url: url });
  if (!r.ok) return r;
  const res = await to(tab.id, { type: 'hk-fill-identity', origin: origin, identity: r }, frameId);
  const done = res && res.filled ? res.filled : 0;
  return { ok: done > 0, msg: done > 0 ? 'Filled the address' : 'No address form found on this page' };
}
// logins for a page, with the one picked on the username page first (two-step sign-ins)
async function match(tab, kind, learn) {
  const q = { type: 'match', url: tab.url, kind: kind || 'login', icons: true };   // v1.11: site icons / built-in logos
  if (learn && (kind || 'login') === 'login' && isHttps(tab.url)) q.learn = true;   // v1.10: only the popup asks (never a page's suggestions)
  const r = await ask(q);
  if (r && !q.learn) delete r.nosite;
  if (r && Array.isArray(r.items)) for (const it of r.items) if (it && !iconOk(it.icon)) delete it.icon;
  if (r && r.ok && (kind || 'login') === 'login') {
    const m = await store.get('remember-' + tab.id);
    if (m && m.until > Date.now() && m.site === siteOf(tab.url) && r.items.some(i => i.id === m.id)) r.remembered = m.id;
  }
  return r;
}

// v1.6: passkeys. Only strings and short lists of strings go to the app; the app checks the page's address and the rpId again.
const str = (v, max) => typeof v === 'string' && v.length <= max ? v : '';
const strs = (v, max) => Array.isArray(v) ? v.filter(x => typeof x === 'string' && x.length <= 1400).slice(0, max) : [];
async function passkey(msg, url) {
  if (!isHttps(url)) return { ok: false, error: 'SecurityError', msg: 'Passkeys only work on secure (https) pages' };
  const q = { url: url, rpId: str(msg.rpId, 253) };
  if (msg.type === 'pk-list') return await ask(Object.assign(q, { type: 'passkey-list', allow: strs(msg.allow, 64) }));
  if (msg.type === 'pk-get') return await ask(Object.assign(q, { type: 'passkey-get', id: str(msg.id, 64), challenge: str(msg.challenge, 1400), allow: strs(msg.allow, 64) }));
  return await ask(Object.assign(q, { type: 'passkey-create', rpName: str(msg.rpName, 256), challenge: str(msg.challenge, 1400), userId: str(msg.userId, 100), userName: str(msg.userName, 256),
    displayName: str(msg.displayName, 256), algs: strs(msg.algs, 20), exclude: strs(msg.exclude, 64) }));
}

// v1.9 (Hallow Keys 2.22): "Scan QR code on this page" (the popup asks). A picture of the visible tab as the browser draws it, where the top
// page's QR-looking pictures are and the pixels of its own canvases / same-origin images go to Hallow Keys, which reads the codes itself
// and keeps the 2FA key - this extension only sees titles, usernames and the code to type. https pages only, the top page only.
async function scanQr(tab) {
  const url = tab && tab.url; const origin = originOf(url);
  if (!origin) return { ok: false, msg: 'Not a web page' };
  if (!isHttps(url)) return { ok: false, msg: '2FA QR codes are only read on secure (https) pages' };
  let shot = null;
  try { shot = await chrome.tabs.captureVisibleTab(tab.windowId, { format: 'png' }); } catch (e) { shot = null; }
  const p = (await to(tab.id, { type: 'hk-qr-find', origin: origin }, 0)) || {};   // frame 0 = the top page only
  const now = await Promise.resolve(chrome.tabs.get(tab.id)).catch(() => null);
  if (!now || originOf(now.url) !== origin) return { ok: false, msg: 'The page changed to another site - nothing was read' };
  const images = Array.isArray(p.images) ? p.images.filter(x => typeof x === 'string' && x.startsWith('data:image/') && x.length < 8000000).slice(0, 6) : [];
  const crops = Array.isArray(p.rects) ? p.rects.filter(r => Array.isArray(r) && r.length === 4 && r.every(n => typeof n === 'number' && isFinite(n))).slice(0, 12) : [];
  if (typeof shot !== 'string' || !shot.startsWith('data:image/')) shot = null;
  if (!shot && !images.length) return { ok: false, msg: 'Couldn\'t take a picture of this tab - click the Hallow Keys button and try again' };
  const q = { type: 'totp-scan', url: now.url, crops: crops, vw: typeof p.vw === 'number' && isFinite(p.vw) ? p.vw : 0, images: images };
  if (shot) q.shot = shot;
  const r = await ask(q); q.shot = null; q.images = null; shot = null;
  return r;
}
async function scanSave(tab, msg) {
  const url = tab && tab.url;
  if (!isHttps(url)) return { ok: false, msg: '2FA QR codes are only read on secure (https) pages' };
  const q = { type: 'totp-scan-save', url: url, token: str(msg.token, 64) };
  if (msg.create) { q.create = true; q.title = str(msg.title, 200); } else q.id = str(msg.id, 64);
  if (msg.replace === true) q.replace = true;
  return await ask(q);
}
// v1.10 (Hallow Keys 2.23): learn as you go - "Add example.com to <title>?" after your click in the popup: the tab's own https address (the
// top page), the login you were asked about; from a sign-in (pending) only for the site you signed in on. Hallow Keys checks it all again
// and saves through its normal vault save. action: add, later (Not now), never (Never for this login).
async function addWebsite(tab, msg) {
  const url = tab && tab.url;
  if (!originOf(url)) return { ok: false, msg: 'Not a web page' };
  if (!isHttps(url)) return { ok: false, msg: 'Websites are only added from secure (https) pages' };
  const q = { type: 'add-website', url: url, top: true, id: str(msg.id, 64), action: ['add', 'later', 'never'].includes(msg.action) ? msg.action : 'add' };
  if (msg.pending) {
    const k = 'pending-' + tab.id; const p = await store.get(k);
    if (!p || !p.nosite || p.nosite.id !== q.id) return { ok: false, msg: 'Nothing to add - sign in again' };
    if (siteOf(p.url) !== siteOf(url)) return { ok: false, msg: 'The page changed to another site - nothing was added' };
    await store.remove(k); chrome.action.setBadgeText({ tabId: tab.id, text: '' });
  }
  return await ask(q);
}
async function handle(msg, sender) {
  if (!msg || typeof msg.type !== 'string' || sender.id !== chrome.runtime.id) return null;
  if (msg.type === 'popup-open') return await ask({ type: 'open' });
  if (msg.type.startsWith('popup-')) {
    if (sender.tab) return null;   // only the popup (an extension page), never a web page
    if (msg.type === 'popup-status') return await ask({ type: 'status' });
    const tab = msg.tabId !== undefined ? await chrome.tabs.get(msg.tabId) : null;
    if (!tab) return { ok: false };
    if (msg.type === 'popup-match') return await match(tab, msg.kind, true);
    if (msg.type === 'popup-search') {   // v1.11: titles, usernames, websites and icons only (Hallow Keys 2.30+)
      const r = await ask({ type: 'search', q: str(msg.q, 100), url: tab.url, icons: true });
      if (r && Array.isArray(r.items)) for (const it of r.items) if (it && !iconOk(it.icon)) delete it.icon;
      return r;
    }
    if (msg.type === 'popup-show') return await ask({ type: 'open', id: str(msg.id, 64) });   // v1.11: a search result for another site: shown in Hallow Keys
    if (msg.type === 'popup-add-website') return await addWebsite(tab, msg);   // v1.10
    if (msg.type === 'popup-fill') return await fill(tab, msg.id);
    if (msg.type === 'popup-totp') return await fillTotp(tab, msg.id);
    if (msg.type === 'popup-card') return await fillCard(tab, msg.id, undefined, !!msg.cvc);
    if (msg.type === 'popup-identity') return await fillIdentity(tab, msg.id);
    if (msg.type === 'popup-scan') return await scanQr(tab);   // v1.9
    if (msg.type === 'popup-scan-save') return await scanSave(tab, msg);
    if (msg.type === 'popup-scan-cancel') return await ask({ type: 'totp-scan-cancel', token: str(msg.token, 64) });
    if (msg.type === 'popup-code') { const r = await ask({ type: 'totp', id: str(msg.id, 64), url: tab.url }); return r && r.ok ? { ok: true, totp: r.totp, left: r.left } : r; }   // the code shown after a scan, fresh
    if (msg.type === 'popup-pending') { const p = await store.get('pending-' + tab.id); return p ? { host: p.host, username: p.username, state: p.state, signup: !!p.signup, nosite: p.nosite || null } : null; }
    if (msg.type === 'popup-save') {
      const k = 'pending-' + tab.id; const p = await store.get(k);
      await store.remove(k); chrome.action.setBadgeText({ tabId: tab.id, text: '' });
      if (!p || !msg.save) return { ok: true };
      return await ask({ type: 'save', url: p.url, username: p.username, password: p.password });
    }
    return null;
  }
  // from the content script in a page
  if (!sender.tab) return null;
  const top = originOf(sender.tab.url), here = originOf(sender.url);
  if (!top || !here) return null;
  const otherFrame = here !== top;
  if (otherFrame) {   // cross-origin frames get nothing - v1.11: but a 2FA box in a frame of the same site (https) gets its code
    const otp = msg.type === 'otp-ready' || msg.type === 'inline-totp' || (msg.type === 'inline-match' && msg.otp === true);
    if (!otp || !sameSiteFrame(sender.url, sender.tab.url)) return null;
  }
  const tab = sender.tab, frame = sender.frameId;
  const frameOpt = otherFrame ? { frameUrl: sender.url } : {};
  switch (msg.type) {
    case 'inline-match': return await match(tab, msg.kind);
    case 'inline-fill': return await fill(tab, msg.id, frame);
    case 'inline-totp': return await fillTotp(tab, msg.id, frame, null, frameOpt);
    case 'inline-masked': {   // v1.11: a masked address from Hallow Email for this sign-up page (the top page only; Hallow Email asks you first)
      if (frame !== 0) return null;
      const r = await askLong({ type: 'masked-new', url: tab.url });
      return r && r.ok ? { ok: true, address: String(r.address || '') } : { ok: false, msg: (r && r.msg) || 'Hallow Email didn\'t answer' };
    }
    case 'login-ready': {   // v1.11: "Open and fill" in Hallow Keys - this page's login, once (the top page only)
      if (frame !== 0) return null;
      const r = await ask({ type: 'open-fill', url: tab.url });
      if (!r || !r.ok || typeof r.id !== 'string') return null;
      return await fill(tab, r.id, frame);
    }
    case 'inline-card': return await fillCard(tab, msg.id, frame, !!msg.cvc);
    case 'inline-identity': return await fillIdentity(tab, msg.id, frame);
    case 'pk-status': return await ask({ type: 'status' });
    case 'pk-list': case 'pk-get': case 'pk-create': return await passkey(msg, sender.url);
    case 'otp-ready': {
      // a 2FA box appeared: right after a password fill with a 2FA key, on the same site, in this tab - fill the code once
      const k = 'totpnext-' + tab.id; const p = await store.get(k);
      if (!p || p.until < Date.now()) { if (p) await store.remove(k); return null; }
      if (siteOf(p.url) !== siteOf(otherFrame ? sender.url : tab.url)) return null;
      const opt = Object.assign({ auto: true }, frameOpt);
      let r = await fillTotp(tab, p.id, frame, p.url, opt);
      if (!r.ok && r.needAllow) {   // v1.11: a local device's plain http page - Hallow Keys asks you once, in its own window
        const a = await ask({ type: 'allow-local', id: p.id, url: otherFrame ? sender.url : tab.url });
        if (a && a.ok && a.allowed) r = await fillTotp(tab, p.id, frame, p.url, opt);
        else { await store.remove(k); return { ok: false, msg: (a && a.msg) || 'Not allowed' }; }
      }
      if (!r.ok && r.suggest) { await store.remove(k); return { ok: false, suggest: true, id: p.id }; }   // v1.11: "Fill 2FA codes automatically" is off
      if (r.ok) await store.remove(k);
      return { ok: r.ok };
    }
    case 'username-step':
      if (typeof msg.username === 'string' && msg.username.length <= 500) await store.set('step-' + tab.id, { username: msg.username, site: siteOf(tab.url), until: Date.now() + REMEMBER_MS });
      return null;
    case 'submitted': {
      // a login or sign-up form was sent: offer to save it (the popup asks you; nothing is saved without your OK)
      let user = typeof msg.username === 'string' ? msg.username : '';
      if (!user) { const st = await store.get('step-' + tab.id); if (st && st.until > Date.now() && st.site === siteOf(tab.url)) user = st.username; }
      const learn = frame === 0 && isHttps(tab.url);   // v1.10: "you signed in with a login that has no website" - the top page of an https page only
      const q = { type: 'save-check', url: tab.url, username: user, password: msg.password }; if (learn) q.learn = true;
      const c = await ask(q);
      const ns = learn && c.ok && c.nosite && typeof c.nosite.id === 'string' ? { id: c.nosite.id, title: String(c.nosite.title || ''), username: String(c.nosite.username || ''), site: String(c.nosite.site || '') } : null;
      if (c.ok && (c.state === 'new' || c.state === 'update' || ns)) {
        await store.set('pending-' + tab.id, { url: tab.url, host: new URL(tab.url).host, username: user, password: msg.password, state: c.state, signup: !!msg.signup, nosite: ns });
        chrome.action.setBadgeText({ tabId: tab.id, text: '1' }); chrome.action.setBadgeBackgroundColor({ color: '#F07820' });
      }
      return null;
    }
  }
  return null;
}
chrome.runtime.onMessage.addListener((msg, sender, send) => { handle(msg, sender).then(send, () => send(null)); return true; });
chrome.tabs.onRemoved.addListener(id => { for (const k of ['pending-', 'remember-', 'totpnext-', 'step-']) chrome.storage.session.remove(k + id); });
chrome.storage.session.setAccessLevel && chrome.storage.session.setAccessLevel({ accessLevel: 'TRUSTED_CONTEXTS' });
if (typeof globalThis !== 'undefined' && globalThis.__hallowKeysBgTest) globalThis.__hallowKeysBgTest({ handle, siteOf, fill, fillCard, match, scanQr, scanSave, addWebsite, fillTotp, sameSiteFrame, isLan, T });
