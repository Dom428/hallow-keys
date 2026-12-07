// Hallow Keys extension - in the page. Never fills by itself: only when you pick something - in the suggestions under a box,
// the key icon or the extension's popup (the one exception: right after you filled a login that has a 2FA key, its code goes into
// the 2FA box on the next page of the same site, within 2 minutes). Only visible fields are filled, only in the top page or frames
// with the same origin as it, and cards and addresses only on https pages.
// v1.5: cards (checkout forms, split expiry and number boxes, the security code only after a second click or the setting) and
// addresses; suggestions under the focused box in a closed shadow root (titles and usernames only - nothing secret goes into the
// page until you pick one); two-step sign-ins; sign-up forms offered for saving.
// v1.6: passkey autofill - while the site waits for a passkey (mediation "conditional", see webauthn-bridge.js), the suggestions under a
// username box start with the site's passkeys from Hallow Keys.
// v1.8 (Hallow Keys 2.16): what Hallow Keys turned off (Autofill and autosave) isn't offered; Instant login - after a fill that Hallow Keys
// marked as allowed, the form is sent too, but only in the top page and only when the whole page has exactly one visible password box.
// v1.11 (Hallow Keys 2.32): 2FA boxes found better - split boxes without maxlength (a row of 4-8 small boxes), "security code" / "6-digit
// code" boxes, a 2FA step that appears without a new page (shown by CSS: the page is watched for that too); a 2FA box in a frame of the same
// https site; a one-click "Fill the 2FA code" suggestion when Hallow Keys' "Fill 2FA codes automatically" is off; site icons / built-in logos
// in the suggestions; "Use a masked email (Hallow Email)" under a sign-up form's email box; "Open and fill" from Hallow Keys.
'use strict';
(function () {
  if (window.__hallowKeysLoaded) return; window.__hallowKeysLoaded = true;
  const HK = {};
  const api = (typeof chrome !== 'undefined' && chrome.runtime && chrome.runtime.id) ? chrome : null;
  function send(msg) {
    return new Promise(res => {
      if (!api) return res(null);
      try { api.runtime.sendMessage(msg, r => { void (api.runtime.lastError); res(r); }); } catch (e) { res(null); }
    });
  }
  function sameOriginAsTop() { try { return window.top === window || window.top.location.origin === location.origin; } catch (e) { return false; } }
  HK.sameOriginAsTop = sameOriginAsTop;
  const secure = () => location.protocol === 'https:';
  // visible = on the page, has a size, not hidden by CSS, not see-through, and not a hidden input
  function visible(el) {
    if (!el || el.disabled || el.readOnly) return false;
    if (el.type === 'hidden') return false;
    const r = el.getBoundingClientRect(); if (r.width < 4 || r.height < 4) return false;
    for (let e = el; e && e.nodeType === 1; e = e.parentElement) {
      const s = getComputedStyle(e);
      if (s.display === 'none' || s.visibility === 'hidden' || s.visibility === 'collapse' || parseFloat(s.opacity) < 0.1) return false;
    }
    if (r.bottom < 0 || r.right < 0 || r.left > (document.documentElement.scrollWidth + 50) || r.top > document.documentElement.scrollHeight + 50) return false;
    return true;
  }
  HK.visible = visible;
  const typeOf = c => (c.getAttribute('type') || '').toLowerCase();
  const userTypes = ['text', 'email', 'tel', ''];
  function labelText(el) {
    let t = '';
    try { if (el.id) { const l = document.querySelector('label[for="' + CSS.escape(el.id) + '"]'); if (l) t += ' ' + l.textContent; } } catch (e) { }
    const p = el.closest && el.closest('label'); if (p) t += ' ' + p.textContent;
    const lb = el.getAttribute('aria-labelledby'); if (lb) lb.split(/\s+/).forEach(id => { const x = document.getElementById(id); if (x) t += ' ' + x.textContent; });
    return t;
  }
  function desc(el) { return [el.getAttribute('name'), el.id, el.getAttribute('placeholder'), el.getAttribute('aria-label'), el.getAttribute('data-testid'), labelText(el)].join(' ').toLowerCase().replace(/\s+/g, ' '); }
  function ac(el) { return (el.getAttribute('autocomplete') || '').toLowerCase().split(/\s+/).filter(t => t && !/^section-/.test(t) && !['shipping', 'billing', 'home', 'work', 'mobile', 'fax', 'pager', 'on'].includes(t)); }
  HK.desc = desc;

  // ---- logins: the visible password boxes, and for each the visible text/email box just before it in the same form
  function fields() {
    const pw = [...document.querySelectorAll('input[type=password]')].filter(p => visible(p) && p.maxLength !== 1 && !looksOtp(p));
    const all = [...document.querySelectorAll('input')];
    const pairs = pw.map(p => {
      const scope = p.form ? [...p.form.querySelectorAll('input')] : all;
      const i = scope.indexOf(p); let user = null;
      for (let j = i - 1; j >= 0; j--) { const c = scope[j]; if (userTypes.includes(typeOf(c)) && visible(c) && !cardField(c)) { user = c; break; } if (c.type === 'password') break; }
      return { user: user, pass: p };
    });
    if (pairs.length === 0) {   // a "username first" page: just the user box
      const u = all.find(c => userTypes.includes(typeOf(c)) && visible(c) && (/user|mail|login|account|ident/i.test((c.name || '') + ' ' + (c.id || '') + ' ' + (c.autocomplete || '')) || ac(c).includes('username')) && !idOnlyForm(c) && !looksOtp(c));   // v1.11: "login_code" is a 2FA box
      if (u) pairs.push({ user: u, pass: null });
    }
    return pairs;
  }
  HK.fields = fields;
  // an email box inside an address form isn't a "username first" page
  function idOnlyForm(c) { const f = c.form; if (!f) return false; return [...f.querySelectorAll('input,select,textarea')].filter(x => x !== c && visible(x) && idField(x)).length >= 2; }

  // ---- 2FA code boxes (v1.3; v1.11: split boxes without maxlength, "security code" / "6-digit code" boxes, never mistaken for a username)
  const otpRe = /one.?time|\botp|totp|2fa|mfa|two.?factor|verification.?code|verify.?code|auth\w*.?code|passcode|sms.?code|login.?code|security.?code|digit.?code|\bcode\b|token|verif|authenticat|dynamic.?(code|password)|\u9a8c\u8bc1\u7801|\u52a8\u6001/i;
  const notOtpRe = /captcha|promo|coupon|voucher|gift|zip|post.?code|postal|referr|invite|discount|country|area|phone|tel(ephone)?\b|card|cvc|cvv|search/i;
  const numericish = i => /numeric|decimal/.test((i.getAttribute('inputmode') || '').toLowerCase()) || ['tel', 'number'].includes(typeOf(i)) || /\\d|\[0-9\]/.test(i.getAttribute('pattern') || '');
  function looksOtp(i) {
    if (!i || i.tagName !== 'INPUT') return false;
    if (ac(i).includes('one-time-code')) return true;
    const d = [i.name, i.id, i.placeholder, i.getAttribute('aria-label') || '', i.getAttribute('autocomplete') || '', i.getAttribute('data-testid') || ''].join(' ');
    if (notOtpRe.test(d)) return false;
    if (/one.?time|\botp|totp|2fa|mfa|two.?factor|verification.?code|verify.?code|auth\w*.?code|passcode|login.?code|security.?code|digit.?code/i.test(d)) return true;
    return /\bcode\b|token|verif/i.test(d) && (numericish(i) || (i.maxLength >= 4 && i.maxLength <= 8));
  }
  HK.looksOtp = looksOtp;
  const smallBox = i => { const r = i.getBoundingClientRect(); return r.width > 0 && r.width <= 72; };
  function otpFields() {
    const login = new Set(); for (const f of fields()) { if (f.user) login.add(f.user); }
    const cards = [...document.querySelectorAll('input')].some(x => visible(x) && cardField(x) === 'number');   // "security code" is a card's only next to a card number
    const vis = [...document.querySelectorAll('input')].filter(i => ['text', 'tel', 'number', 'password', ''].includes(typeOf(i)) && !login.has(i) && !(cards && cardField(i)) && visible(i));
    const one = vis.find(i => ac(i).includes('one-time-code') && i.maxLength !== 1 && !smallBox(i) && typeOf(i) !== 'password');
    if (one) return [one];
    const groups = new Map();   // split boxes: 4-8 single-digit boxes side by side (maxlength 1, or small boxes in a row)
    for (const i of vis.filter(x => x.maxLength === 1 || (x.maxLength < 0 || x.maxLength > 1) && smallBox(x) && (numericish(x) || looksOtp(x) || ac(x).includes('one-time-code')))) {
      const k = i.parentElement && i.parentElement.children.length >= 4 && [...i.parentElement.children].filter(c => c.tagName === 'INPUT').length >= 4 ? i.parentElement : (i.parentElement && i.parentElement.parentElement) || i.form || document.body;
      if (!groups.has(k)) groups.set(k, []); groups.get(k).push(i);
    }
    for (const g of groups.values()) if (g.length >= 4 && g.length <= 8) return g;
    const named = vis.find(i => i.maxLength !== 1 && typeOf(i) !== 'password' && looksOtp(i));
    return named ? [named] : [];
  }
  HK.otpFields = otpFields;

  // ---- v1.5 cards: what a box is for (autocomplete cc-*, then its name / id / placeholder / label)
  const rx = {
    cvc: /\b(cvc2?|cvv2?|csc|cid|cvn)\b|security.?(code|number)|card.?(code|verification)|verification.?(value|number)/,
    number: /card.?(number|no\b|num)|\bcc.?(number|num|no)\b|ccnum|cardnumber|credit.?card.?(number|no)?$|kartennummer|num[eé]ro.?(de.?)?carte|\bpan\b/,
    name: /card.?holder|name.?on.?(the.?)?card|\bcc.?name|holder.?name|card.?name|cardholder|nombre.?(del.?)?titular/,
    month: /exp\w*.?(month|mon|mm)\b|(card|cc).?(month|mm)\b|exp.?m\b|\bmm\b|\bmonth\b/,
    year: /exp\w*.?(year|yr|yy)|(card|cc).?(year|yy)|exp.?y\b|\byy(yy)?\b|\byear\b/,
    exp: /expir|exp.?date|\bexp\b|mm.?\/?.?yy|valid.?(thru|through|until|to)|cc.?exp|card.?exp|ablauf/
  };
  function looksMonthSelect(el) { if (el.tagName !== 'SELECT') return false; const o = [...el.options].map(x => (x.value + ' ' + x.text).toLowerCase()); return o.length >= 12 && o.length <= 14 && o.filter(t => /\b(0?[1-9]|1[0-2])\b|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec/.test(t)).length >= 12; }
  function looksYearSelect(el) { if (el.tagName !== 'SELECT') return false; const y = new Date().getFullYear(); return [...el.options].filter(x => { const n = parseInt(x.value || x.text, 10); return (n >= y - 1 && n <= y + 25) || (n >= (y % 100) - 1 && n <= (y % 100) + 25 && /^\d{2}$/.test((x.value || x.text).trim())); }).length >= 4; }
  function cardField(el) {
    if (!el || !el.tagName) return null;
    const t = typeOf(el); if (el.tagName === 'INPUT' && !['text', 'tel', 'number', 'password', ''].includes(t)) return null;
    const a = ac(el);
    if (a.includes('cc-number')) return 'number'; if (a.includes('cc-csc')) return 'cvc'; if (a.includes('cc-exp')) return 'exp';
    if (a.includes('cc-exp-month')) return 'month'; if (a.includes('cc-exp-year')) return 'year';
    if (a.includes('cc-name') || a.includes('cc-given-name') || a.includes('cc-family-name')) return 'name';
    if (a.some(x => ['username', 'current-password', 'new-password', 'email', 'one-time-code', 'name', 'given-name', 'family-name', 'tel', 'postal-code'].includes(x))) return null;
    const d = desc(el); if (!d.trim()) return null;
    if (rx.cvc.test(d)) return 'cvc';
    if (rx.number.test(d)) return 'number';
    if (rx.name.test(d)) return 'name';
    if (/(exp|valid|card|cc)/.test(d) || el.tagName === 'SELECT') {
      if (rx.month.test(d) && !rx.year.test(d)) return 'month';
      if (rx.year.test(d) && !rx.month.test(d)) return 'year';
    }
    if (rx.exp.test(d)) return 'exp';
    if (looksMonthSelect(el) && /exp|card|cc|month/.test(d)) return 'month';
    if (looksYearSelect(el) && /exp|card|cc|year/.test(d)) return 'year';
    return null;
  }
  HK.cardField = cardField;
  // the card form: the visible boxes of the form (or page) that has a visible card number box
  function cardForm(near) {
    const nums = [...document.querySelectorAll('input')].filter(i => visible(i) && cardField(i) === 'number');
    if (!nums.length) return null;
    let scopeEl = near && near.form ? near.form : (nums[0].form || null);
    if (near && !near.form) scopeEl = null;
    const all = [...(scopeEl || document).querySelectorAll('input,select')].filter(visible);
    const f = { number: [], name: [], exp: [], month: [], year: [], cvc: [] };
    for (const el of all) { const k = cardField(el); if (k) f[k].push(el); }
    if (!f.number.length) return null;
    return f;
  }
  HK.cardForm = cardForm;

  // ---- v1.5 addresses / identities
  const idRx = [
    ['email', /e.?mail/], ['tel', /phone|\btel\b|mobile|telefon/],
    ['given', /first.?name|\bfname\b|given|forename|vorname|pr[eé]nom/], ['family', /last.?name|\blname\b|surname|family.?name|nachname/],
    ['address2', /address.?(line)?.?2\b|addr.?2|apartment|suite|\bapt\b|address2|street2/], ['address1', /address.?(line)?.?1\b|addr.?1|street|address1|stra(ss|ß)e|\baddress\b/],
    ['city', /\bcity\b|\btown\b|locality|suburb|\bort\b|ville/], ['state', /\bstate\b|province|region|county/],
    ['postcode', /post.?code|\bzip\b|zip.?code|postal|\bplz\b/], ['country', /country|\bland\b|pays/],
    ['name', /full.?name|your.?name|^\s*name\b|\bname\s*$|recipient/]
  ];
  const idAc = { 'name': 'name', 'given-name': 'given', 'family-name': 'family', 'email': 'email', 'tel': 'tel', 'tel-national': 'tel', 'street-address': 'address', 'address-line1': 'address1', 'address-line2': 'address2', 'address-level2': 'city', 'address-level1': 'state', 'postal-code': 'postcode', 'country': 'country', 'country-name': 'country' };
  function idField(el) {
    if (!el || !el.tagName) return null;
    const t = typeOf(el);
    if (el.tagName === 'INPUT' && !['text', 'email', 'tel', ''].includes(t)) return null;
    if (cardField(el)) return null;
    const a = ac(el);
    for (const x of a) if (idAc[x]) return idAc[x];
    if (a.some(x => ['username', 'current-password', 'new-password', 'one-time-code', 'off', 'organization'].includes(x))) return null;
    if (t === 'email') return 'email';
    if (t === 'tel') return 'tel';
    const d = desc(el); if (!d.trim()) return null;
    if (/user|login|company|organi[sz]ation|business|search|coupon|promo|captcha|card|holder/.test(d)) return null;
    for (const [k, r] of idRx) if (r.test(d)) return el.tagName === 'TEXTAREA' && (k === 'address1') ? 'address' : k;
    return null;
  }
  HK.idField = idField;
  // an address form: two or more different kinds of address boxes together (not a login or card form)
  function idForm(near) {
    const scopeEl = near && near.form ? near.form : null;
    const login = new Set(); for (const p of fields()) { if (p.user) login.add(p.user); if (p.pass) login.add(p.pass); }
    const all = [...(scopeEl || document).querySelectorAll('input,select,textarea')].filter(el => visible(el) && !login.has(el));
    const f = {}; let kinds = 0;
    for (const el of all) { const k = idField(el); if (!k) continue; if (!f[k]) { f[k] = []; kinds++; } f[k].push(el); }
    return kinds >= 2 ? f : null;
  }
  HK.idForm = idForm;

  // ---- setting values the way a person typing would (frameworks listen for input / change)
  function setValue(el, v) {
    if (el.tagName === 'SELECT') { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); return; }
    const proto = Object.getPrototypeOf(el); const d = Object.getOwnPropertyDescriptor(proto, 'value') || Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
    d.set.call(el, v); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true }));
  }
  // pick the option of a <select> that fits; true if one did
  function choose(sel, test) { const o = [...sel.options].find(x => !x.disabled && test((x.value || '').trim().toLowerCase(), (x.text || '').trim().toLowerCase())); if (!o) return false; setValue(sel, o.value); return true; }
  const months = ['jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'];

  function fillTotp(code) {
    if (!(sameOriginAsTop() || secure()) || !code) return 0;   // v1.11: a frame of the same https site too (the extension checked which)
    const boxes = otpFields(); if (!boxes.length) return 0;
    if (boxes.length === 1) { setValue(boxes[0], code); return 1; }
    for (let i = 0; i < boxes.length && i < code.length; i++) setValue(boxes[i], code[i]);
    return boxes.length;
  }
  HK.fillTotp = fillTotp;
  function fill(username, password, totp, submit) {
    if (!sameOriginAsTop()) return { filled: 0 };
    let n = 0, t = 0, passEl = null;
    for (const f of fields()) {
      if (f.user && username) { setValue(f.user, username); n++; }
      if (f.pass && password) { setValue(f.pass, password); n++; passEl = f.pass; break; }   // the first visible password box only
    }
    if (totp && otpFields().length) t = fillTotp(totp) > 0 ? 1 : 0;
    const submitted = submit === true && passEl ? instantSubmit(passEl) : false;
    return { filled: n + t, totp: t > 0, submitted: submitted };
  }
  HK.fill = fill;
  // v1.8 Instant login: send the sign-in form - never in a frame, never when the page has more than one visible password box
  function instantSubmit(p) {
    if (window.top !== window) return false;
    if ([...document.querySelectorAll('input[type=password]')].filter(visible).length !== 1) return false;
    const isSubmit = x => visible(x) && (x.tagName === 'BUTTON' ? (x.getAttribute('type') || 'submit').toLowerCase() === 'submit' : (x.type || '').toLowerCase() === 'submit');
    const f = p.form;
    if (f) {
      const b = [...f.querySelectorAll('button,input[type=submit]')].find(isSubmit);
      try { if (f.requestSubmit) f.requestSubmit(b || undefined); else if (b) b.click(); else f.submit(); return true; } catch (e) { return false; }
    }
    const box = p.parentElement; const b = box && [...box.querySelectorAll('button,input[type=submit]')].find(visible);
    if (b) { b.click(); return true; }
    return false;
  }
  HK.instantSubmit = instantSubmit;

  // v1.5: a card. onlyCvc = the second click (just the security code). Returns { filled, needCvc }
  function fillCard(c, onlyCvc, near) {
    if (!sameOriginAsTop() || !secure() || !c) return { filled: 0 };
    const f = cardForm(near); if (!f) return { filled: 0 };
    let n = 0;
    if (onlyCvc) { if (c.cvc) for (const el of f.cvc) { setValue(el, c.cvc); n++; } return { filled: n, needCvc: false }; }
    const digits = (c.number || '').replace(/\D/g, '');
    if (digits && f.number.length > 1) {   // split into boxes of 4
      let at = 0; for (const el of f.number) { const len = el.maxLength > 0 && el.maxLength < 10 ? el.maxLength : 4; setValue(el, digits.substr(at, len)); at += len; n++; }
    } else if (digits) { setValue(f.number[0], digits); n++; }
    if (c.holder) for (const el of f.name) { setValue(el, c.holder); n++; }
    const mm = c.expMonth, yyyy = c.expYear;
    if (mm && yyyy) {
      const yy = yyyy.slice(-2), mi = parseInt(mm, 10);
      for (const el of f.exp) {
        if (el.tagName === 'SELECT') { if (choose(el, (v, t) => v.replace(/\s/g, '').includes(mm + '/' + yy) || t.replace(/\s/g, '').includes(mm + '/' + yy))) n++; continue; }
        const hint = ((el.getAttribute('placeholder') || '') + ' ' + desc(el)).toLowerCase();
        const v = /yyyy/.test(hint) || (el.maxLength >= 7 && el.maxLength < 10 && !/yy\b/.test(hint)) ? mm + '/' + yyyy : el.maxLength === 4 ? mm + yy : /mm\s?-\s?yy/.test(hint) ? mm + '-' + yy : (/mm \/ yy/.test(hint) ? mm + ' / ' + yy : mm + '/' + yy);
        setValue(el, v); n++;
      }
      for (const el of f.month) {
        if (el.tagName === 'SELECT') { if (choose(el, (v, t) => parseInt(v, 10) === mi || parseInt(t, 10) === mi || t.startsWith(months[mi - 1]) || v.startsWith(months[mi - 1]))) n++; }
        else { setValue(el, el.maxLength === 1 ? String(mi) : mm); n++; }
      }
      for (const el of f.year) {
        if (el.tagName === 'SELECT') { if (choose(el, (v, t) => v === yyyy || t === yyyy || v === yy || t === yy || v.endsWith(yyyy))) n++; }
        else { setValue(el, el.maxLength === 2 || /\byy\b/.test(desc(el) + ' ' + (el.getAttribute('placeholder') || '').toLowerCase()) && !/yyyy/.test((el.getAttribute('placeholder') || '').toLowerCase()) ? yy : yyyy); n++; }
      }
    }
    let needCvc = false;
    if (f.cvc.length) { if (c.cvc) { for (const el of f.cvc) { setValue(el, c.cvc); n++; } } else needCvc = true; }
    return { filled: n, needCvc: needCvc };
  }
  HK.fillCard = fillCard;

  // countries: a few names and codes so "United Kingdom" picks "GB" / "UK" in a list
  const countries = { gb: ['united kingdom', 'uk', 'great britain', 'britain', 'england', 'scotland', 'wales', 'northern ireland', 'gbr'], us: ['united states', 'united states of america', 'usa', 'us', 'america'], ca: ['canada', 'can'], au: ['australia', 'aus'], nz: ['new zealand', 'nzl'],
    ie: ['ireland', 'irl', 'eire'], de: ['germany', 'deutschland', 'deu'], fr: ['france', 'fra'], es: ['spain', 'españa', 'espana', 'esp'], it: ['italy', 'italia', 'ita'], nl: ['netherlands', 'the netherlands', 'holland', 'nederland', 'nld'], be: ['belgium', 'belgique', 'belgië', 'bel'],
    pt: ['portugal', 'prt'], se: ['sweden', 'sverige', 'swe'], no: ['norway', 'norge', 'nor'], dk: ['denmark', 'danmark', 'dnk'], fi: ['finland', 'suomi', 'fin'], pl: ['poland', 'polska', 'pol'], at: ['austria', 'österreich', 'aut'], ch: ['switzerland', 'schweiz', 'suisse', 'che'],
    jp: ['japan', 'jpn'], in: ['india', 'ind'], br: ['brazil', 'brasil', 'bra'], mx: ['mexico', 'méxico', 'mex'], za: ['south africa', 'zaf'], sg: ['singapore', 'sgp'], cn: ['china', 'chn'], kr: ['south korea', 'korea', 'kor'] };
  function countryCode(s) { s = (s || '').trim().toLowerCase().replace(/\./g, ''); if (!s) return null; if (countries[s]) return s; for (const k in countries) if (countries[k].includes(s)) return k; return null; }
  HK.countryCode = countryCode;
  function chooseCountry(sel, country) {
    const want = countryCode(country), name = (country || '').trim().toLowerCase();
    return choose(sel, (v, t) => (name && (t === name || v === name)) || (want && (countryCode(v) === want || countryCode(t) === want)));
  }
  // v1.5: an address
  function fillIdentity(d, near) {
    if (!sameOriginAsTop() || !secure() || !d) return { filled: 0 };
    const f = idForm(near); if (!f) return { filled: 0 };
    let n = 0;
    const put = (k, v) => { if (!v || !f[k]) return; for (const el of f[k]) { if (el.tagName === 'SELECT') { if (k === 'country' ? chooseCountry(el, v) : choose(el, (a, b) => a === v.toLowerCase() || b === v.toLowerCase())) n++; } else { setValue(el, v); n++; } } };
    put('given', d.given); put('family', d.family); put('name', d.name); put('email', d.email); put('tel', d.tel);
    if (f.address) for (const el of f.address) { setValue(el, el.tagName === 'TEXTAREA' ? d.address : (d.address || '').split('\n').map(x => x.trim()).filter(Boolean).join(', ')); n++; }
    if (f.address1 && !f.address2) put('address1', (d.address || '').split('\n').map(x => x.trim()).filter(Boolean).join(', ')); else { put('address1', d.address1); put('address2', d.address2); }
    put('city', d.city); put('postcode', d.postcode); put('country', d.country);
    return { filled: n };
  }
  HK.fillIdentity = fillIdentity;

  // filling: the request comes from the extension itself, with the origin it was matched for
  if (api && api.runtime.onMessage) {
    api.runtime.onMessage.addListener((m, sender, send2) => {
      if (!m || typeof m.type !== 'string' || !m.type.startsWith('hk-fill') || sender.id !== api.runtime.id) return false;
      if (m.origin !== location.origin || !(sameOriginAsTop() || (m.type === 'hk-fill-totp' && secure()))) return false;   // v1.11: 2FA codes also in a same-site https frame
      let r = { filled: 0 };
      if (m.type === 'hk-fill-totp') { r = { filled: fillTotp(m.totp) }; m.totp = null; }
      else if (m.type === 'hk-fill') { r = fill(m.username, m.password, m.totp, m.submit === true); m.password = null; m.totp = null; }
      else if (m.type === 'hk-fill-card') { r = fillCard(m.card, m.onlyCvc, UI.field); if (m.card) { m.card.number = null; m.card.cvc = null; } }
      else if (m.type === 'hk-fill-identity') r = fillIdentity(m.identity, UI.field);
      if (r.filled > 0) send2(r);
      return false;
    });
  }

  // ---- v1.9 (Hallow Keys 2.22) "Scan QR code on this page": where the top page's QR-looking pictures are on the screen (so Hallow Keys
  // can look closely at those parts of the extension's picture of the tab) and the pixels of the page's own canvases and same-origin
  // images. Only in the top page of a secure (https) page, only when the extension asks for this page's origin. Nothing is decoded
  // here and nothing goes into the page: Hallow Keys reads the codes and keeps the 2FA key.
  function qrPixels(el) {
    try {
      if (el.tagName === 'CANVAS') return el.width >= 21 && el.height >= 21 && el.width * el.height <= 4000000 ? el.toDataURL('image/png') : null;
      if (el.tagName === 'IMG' && el.complete && el.naturalWidth >= 21 && el.naturalHeight >= 21) {
        const k = Math.min(1, 1024 / Math.max(el.naturalWidth, el.naturalHeight)); const c = document.createElement('canvas');
        c.width = Math.max(1, Math.round(el.naturalWidth * k)); c.height = Math.max(1, Math.round(el.naturalHeight * k));
        const g = c.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height); g.imageSmoothingEnabled = false; g.drawImage(el, 0, 0, c.width, c.height);
        return c.toDataURL('image/png');   // another site's picture can't be read (the picture of the tab still has it)
      }
    } catch (e) { }
    return null;
  }
  function qrFind() {
    if (window.top !== window || !secure()) return null;
    const vw = window.innerWidth, vh = window.innerHeight, rects = [], images = [];
    for (const el of document.querySelectorAll('img, canvas, svg, object, [role=img]')) {
      if (rects.length >= 12) break;
      const r = el.getBoundingClientRect();
      if (r.width < 40 || r.height < 40 || r.width > 2400 || r.height > 2400) continue;
      const ratio = r.width / r.height; if (ratio < 0.7 || ratio > 1.45) continue;
      if (r.right <= 0 || r.bottom <= 0 || r.left >= vw || r.top >= vh) continue;
      const s = getComputedStyle(el); if (s.display === 'none' || s.visibility === 'hidden' || parseFloat(s.opacity) < 0.1) continue;
      const x = Math.max(0, r.left), y = Math.max(0, r.top);
      rects.push([x, y, Math.min(vw, r.right) - x, Math.min(vh, r.bottom) - y]);
      if (images.length < 6) { const d = qrPixels(el); if (d) images.push(d); }
    }
    return { vw: vw, vh: vh, rects: rects, images: images };
  }
  HK.qrFind = qrFind;
  if (api && api.runtime.onMessage) {
    api.runtime.onMessage.addListener((m, sender, send2) => {
      if (!m || m.type !== 'hk-qr-find' || sender.id !== api.runtime.id) return false;
      if (m.origin !== location.origin || window.top !== window || !secure()) return false;   // the top page of the page that was asked about only
      send2(qrFind());
      return false;
    });
  }

  // ---- v1.5 suggestions under the focused box: a closed shadow root (the page can't read it), titles and usernames only
  const UI = { host: null, root: null, box: null, rows: [], sel: -1, field: null, kind: null, seq: 0, inline: true, cvcFor: null };
  HK.UI = UI;
  function kindOf(el) {
    if (!el || el.tagName === 'BUTTON') return null;
    if (otpFields().includes(el)) return 'otp';
    if (fields().some(p => p.user === el || p.pass === el)) return 'login';
    const c = cardField(el); if (c && cardForm(el)) return 'card';
    const i = idField(el); if (i && idForm(el)) return 'identity';
    return null;
  }
  HK.kindOf = kindOf;
  const css = ':host{all:initial}.box{position:absolute;min-width:240px;max-width:380px;background:#211b2a;border:1px solid #3a3248;border-radius:9px;padding:4px;box-shadow:0 6px 24px rgba(0,0,0,.45);font:13px "Segoe UI",system-ui,sans-serif;color:#ece8f4;z-index:2147483647}' +
    '.row{display:flex;gap:8px;align-items:center;padding:6px 8px;border-radius:6px;cursor:pointer}.row.on,.row:hover{background:#3a2f4a}.row b{display:block;font-weight:600}.row small{display:block;color:#8f88a0;font-size:11px}' +
    '.k{color:#f07820;font-size:13px}.head{padding:4px 8px 2px;color:#8f88a0;font-size:11px;letter-spacing:.3px}' +
    '.ic{flex:none;width:20px;height:20px;border-radius:5px;display:flex;align-items:center;justify-content:center;color:#fff;font:600 11px "Segoe UI",system-ui,sans-serif;overflow:hidden}.ic img{width:20px;height:20px;display:block}' +
    '.mk{margin-top:2px;border-top:1px solid #3a3248;padding-top:6px}';
  function ensureHost() {
    if (UI.host && UI.host.isConnected) return;
    UI.host = document.createElement('hallow-keys-suggest'); UI.root = UI.host.attachShadow({ mode: 'closed' });
    const st = document.createElement('style'); st.textContent = css; UI.root.appendChild(st);
    UI.box = document.createElement('div'); UI.box.className = 'box'; UI.root.appendChild(UI.box);
    UI.box.addEventListener('mousedown', e => e.preventDefault());   // keep the focus in the page's box
    UI.host.style.cssText = 'position:absolute;left:0;top:0;width:0;height:0;z-index:2147483647;';
    document.documentElement.appendChild(UI.host);
  }
  function place() {
    if (!UI.field || !UI.box) return;
    const r = UI.field.getBoundingClientRect();
    UI.box.style.top = (window.scrollY + r.bottom + 3) + 'px'; UI.box.style.left = (window.scrollX + r.left) + 'px'; UI.box.style.width = Math.max(240, Math.min(380, r.width)) + 'px';
  }
  function close() { UI.seq++; UI.rows = []; UI.sel = -1; UI.field = null; UI.kind = null; UI.cvcFor = null; if (UI.host) { UI.host.remove(); UI.host = null; UI.box = null; UI.root = null; } }
  HK.close = close;
  function render(head, rows) {
    ensureHost(); UI.box.replaceChildren(); UI.rows = rows; UI.sel = rows.length ? 0 : -1;
    if (head) { const h = document.createElement('div'); h.className = 'head'; h.textContent = head; UI.box.appendChild(h); }
    rows.forEach((r, i) => {
      const d = document.createElement('div'); d.className = 'row' + (i === 0 ? ' on' : ''); d.setAttribute('data-hk', r.hk || 'row-' + i);
      if (r.tile) d.appendChild(tileOf(r.tile));   // v1.11: the site's icon / built-in logo, else a coloured letter
      else { const k = document.createElement('span'); k.className = 'k'; k.textContent = r.icon || '\u{1F511}'; d.appendChild(k); }
      if (r.cls) d.classList.add(r.cls);
      const t = document.createElement('div'); const b = document.createElement('b'); b.textContent = r.title; t.appendChild(b);
      if (r.sub) { const s = document.createElement('small'); s.textContent = r.sub; t.appendChild(s); }
      d.appendChild(t);
      d.addEventListener('click', e => { if (!e.isTrusted) return; e.preventDefault(); e.stopPropagation(); pick(i); });
      UI.box.appendChild(d);
    });
    place();
  }
  // v1.11: a row's picture - Hallow Keys' icon (a data:image/png URI it sent) or a letter tile in a colour from the site's name
  const TILE = ['#C8414B', '#D9822B', '#C9A227', '#3FA34D', '#2E9E8F', '#2F80C8', '#5B5FC7', '#8E4EC6', '#C2408F', '#7A6A58'];
  function tileOf(t) {
    const s = document.createElement('span'); s.className = 'ic';
    if (typeof t.img === 'string' && /^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(t.img) && t.img.length <= 12000) { const im = document.createElement('img'); im.alt = ''; im.src = t.img; s.appendChild(im); s.setAttribute('data-hk-icon', t.kind === 'logo' ? 'logo' : 'site'); return s; }
    const key = String(t.site || t.title || '?').toLowerCase(); let h = 0; for (const ch of key) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
    s.style.background = TILE[h % TILE.length]; s.textContent = (String(t.title || t.site || '?').trim().match(/[\p{L}\p{N}]/u) || ['?'])[0].toUpperCase(); s.setAttribute('data-hk-icon', 'letter');
    return s;
  }
  HK.tileOf = tileOf;
  function highlight(i) { if (!UI.box) return; UI.sel = i; [...UI.box.querySelectorAll('.row')].forEach((d, j) => d.classList.toggle('on', j === i)); }
  async function pick(i) {
    const r = UI.rows[i]; if (!r) return;
    const field = UI.field;
    if (r.action) await r.action(field);
  }
  // open the suggestions for a box. force = from the key icon (shows "nothing here" messages, and works with suggestions off)
  async function open(field, force) {
    const kind = kindOf(field); if (!kind) { if (force) close(); return; }
    if (!UI.inline && !force) return;
    if ((kind === 'card' || kind === 'identity') && !secure()) return;
    const my = ++UI.seq; UI.field = field; UI.kind = kind;
    const r = await send({ type: 'inline-match', kind: kind === 'otp' ? 'login' : kind, otp: kind === 'otp' });
    if (my !== UI.seq || document.activeElement !== field && !force) return;
    UI.field = field; UI.kind = kind;
    if (!r || r.running === false) { if (force) render(null, [{ title: (r && r.msg) || 'Hallow Keys isn\'t running', sub: null }]); else close(); return; }
    if (r.locked) { render(null, [{ title: 'Hallow Keys is locked', sub: 'Unlock it to see your items', action: () => { close(); send({ type: 'popup-open' }); } }]); return; }
    if (!r.ok) { if (force) render(null, [{ title: r.msg || 'Something went wrong', sub: null }]); else close(); return; }
    if (r.off) { if (force) render(null, [{ title: r.msg || 'Turned off in Hallow Keys', sub: 'Hallow Keys > Autofill and autosave' }]); else close(); return; }   // v1.8
    let items = r.items || [];
    const rows = [];
    if (kind === 'otp') {
      items = items.filter(it => it.totp);
      items.forEach(it => rows.push({ title: it.title, sub: (it.username ? it.username + ' - ' : '') + '2FA code', tile: { img: it.icon, kind: it.iconKind, site: it.site, title: it.title }, action: async () => { close(); await send({ type: 'inline-totp', id: it.id }); } }));
      if (!rows.length) { if (force) render(null, [{ title: 'No 2FA codes for this site', sub: 'Add the 2FA key to the login in Hallow Keys' }]); else close(); return; }
      render('Hallow Keys - 2FA code', rows); return;
    }
    if (kind === 'login') {
      const PK = window.__hallowKeysPasskeys;   // v1.6: passkey autofill on username boxes
      if (PK && PK.active() && !(field.type === 'password')) {
        const pr = await PK.list();
        if (my !== UI.seq) return;
        if (pr && pr.ok) (pr.items || []).forEach((it, i) => rows.push({ hk: 'passkey-' + i, icon: '\u{1F464}', title: it.userName || it.displayName || it.title, sub: 'Passkey - ' + it.title, action: async () => { close(); await PK.pick(it.id); } }));
      }
      if (r.remembered) items = items.slice().sort((a, b) => (b.id === r.remembered) - (a.id === r.remembered));
      items.forEach(it => rows.push({ title: it.title, sub: (it.id === r.remembered ? 'Continue as ' : '') + (it.username || ''), tile: { img: it.icon, kind: it.iconKind, site: it.site, title: it.title }, action: async () => { close(); await send({ type: 'inline-fill', id: it.id }); } }));
      if (signupEmail(field)) rows.push(maskedRow(field));   // v1.11: a sign-up form's email box
      if (!rows.length) { if (force) render(null, [{ title: 'No logins for this site', sub: null }]); else close(); return; }
      render(rows.some(x => x.hk) ? 'Hallow Keys - passkeys and logins' : 'Hallow Keys', rows); return;
    }
    if (kind === 'card') {
      items.forEach(it => rows.push({ title: it.title, sub: it.sub, action: async f => {
        const res = await send({ type: 'inline-card', id: it.id });
        if (res && res.ok && res.needCvc) {   // the security code: only after a second click
          UI.field = f; render('Hallow Keys - card filled', [{ title: 'Fill the security code', sub: it.title + ' - ' + it.sub, action: async () => { close(); await send({ type: 'inline-card', id: it.id, cvc: true }); } }]);
        } else close();
      } }));
      if (!rows.length) { if (force) render(null, [{ title: 'No cards in Hallow Keys', sub: null }]); else close(); return; }
      render('Hallow Keys - cards', rows); return;
    }
    items.forEach(it => rows.push({ title: it.title, sub: it.sub, action: async () => { close(); await send({ type: 'inline-identity', id: it.id }); } }));
    if (!rows.length) { if (force) render(null, [{ title: 'No addresses in Hallow Keys', sub: null }]); else close(); return; }
    render('Hallow Keys - addresses', rows);
  }
  HK.open = open;
  // ---- v1.11 masked addresses: under a sign-up form's email box (a "new password" box, or two password boxes, in the same form), top page only
  function signupEmail(el) {
    if (!el || el.tagName !== 'INPUT' || window.top !== window || typeOf(el) === 'password') return false;
    if (!(typeOf(el) === 'email' || ac(el).includes('email') || ac(el).includes('username') || /e.?mail/.test(desc(el)))) return false;
    const scope = el.form || document;
    const pws = [...scope.querySelectorAll('input[type=password]')].filter(visible);
    return pws.some(p => ac(p).includes('new-password') || /\bnew|confirm|repeat|retype|again|create|choose/.test(desc(p))) || pws.length >= 2 || /sign.?up|register|create.?account|join/i.test((el.form && (el.form.id + ' ' + el.form.className + ' ' + (el.form.getAttribute('action') || ''))) || '');
  }
  HK.signupEmail = signupEmail;
  function maskedRow(field) {
    return { title: 'Use a masked email (Hallow Email)', sub: 'Hallow Email asks you first, then makes a new address for this site', icon: '\u2709', cls: 'mk', hk: 'masked', action: async () => {
      UI.field = field; render('Hallow Keys - masked email', [{ title: 'Waiting for Hallow Email...', sub: 'Answer its question there (up to 90 seconds)', icon: '\u2709' }]);
      const my = UI.seq;
      const r = await send({ type: 'inline-masked' });
      if (my !== UI.seq && UI.field !== field) return;
      if (r && r.ok && r.address) { setValue(field, r.address); close(); return; }
      UI.field = field; render('Hallow Keys - masked email', [{ title: (r && r.msg) || 'Hallow Email didn\'t answer', sub: null, icon: '\u2709' }]);
    } };
  }
  HK.maskedRow = maskedRow;

  // the key icon in password, 2FA and card number boxes: a click (a real one, not a script's) opens the same list
  function addIcon(p, otp) {
    if (p.dataset.hkIcon) return; p.dataset.hkIcon = '1';
    const host = document.createElement('span'); const root = host.attachShadow({ mode: 'closed' });
    root.innerHTML = '<style>button{all:unset;cursor:pointer;width:18px;height:18px;display:flex;align-items:center;justify-content:center;border-radius:4px;background:#2a2333;color:#f07820;font:12px sans-serif}</style>' +
      '<button title="' + (otp ? 'Fill the 2FA code from Hallow Keys' : 'Fill from Hallow Keys') + '">&#128273;</button>';
    host.style.cssText = 'position:absolute;z-index:2147483646;';
    const placeIcon = () => { const r = p.getBoundingClientRect(); host.style.top = (window.scrollY + r.top + (r.height - 18) / 2) + 'px'; host.style.left = (window.scrollX + r.right - 24) + 'px'; host.style.display = visible(p) ? 'block' : 'none'; };
    document.body.appendChild(host); placeIcon();
    window.addEventListener('resize', placeIcon); window.addEventListener('scroll', placeIcon, true);
    const btn = root.querySelector('button');
    btn.addEventListener('mousedown', e => e.preventDefault());
    btn.addEventListener('click', ev => {
      if (!ev.isTrusted) return; ev.preventDefault(); ev.stopPropagation();
      if (UI.field === p && UI.host) { close(); return; }
      p.focus(); open(p, true);
    });
  }
  let otpAsked = null, loginAsked = null;
  function scan() {
    const top = sameOriginAsTop();
    if (!top && !secure()) return;   // v1.11: a frame of another origin: only 2FA boxes, only https (the extension checks it's the same site)
    if (top) document.querySelectorAll('input[type=password]').forEach(p => { if (visible(p) && p.maxLength !== 1) addIcon(p); });
    const o = otpFields();
    if (o.length) {
      addIcon(o[o.length - 1], true);
      // v1.5: a 2FA box appeared - if you just filled a login with a 2FA key on this site, the extension fills the code
      const key = location.href + '|' + o.length; if (otpAsked !== key) { otpAsked = key; send({ type: 'otp-ready' }).then(r => { if (r && r.suggest) suggestCode(o, r.id); }); }
    }
    if (!top) return;
    // v1.11: "Open and fill" in Hallow Keys - the first sign-in page of that site (the top page only)
    if (window.top === window && fields().some(f => f.pass)) { const k = location.href; if (loginAsked !== k) { loginAsked = k; send({ type: 'login-ready' }); } }
    if (secure()) { const c = cardForm(); if (c) addIcon(c.number[0]); }
  }
  HK.scan = scan;
  // v1.11: "Fill 2FA codes automatically" is off in Hallow Keys - one click fills it
  function suggestCode(boxes, id) {
    const f = boxes[0]; if (!f || !f.isConnected || !visible(f) || typeof id !== 'string') return;
    UI.field = f; UI.kind = 'otp'; ++UI.seq;
    render('Hallow Keys - 2FA code', [{ title: 'Fill the 2FA code', sub: 'Your login was just filled - click to fill its 2FA code too', action: async () => { close(); await send({ type: 'inline-totp', id: id }); } }]);
  }
  HK.suggestCode = suggestCode;

  // saving: when a form with a password is sent, offer to save it (the popup asks - nothing is saved without your OK).
  // v1.5: sign-up and change-password forms (a "new password" box, or a password typed twice) offer the new password.
  function captured(form) {
    const scope = form || document;
    const pws = [...scope.querySelectorAll('input[type=password]')].filter(x => x.value && visible(x));
    if (!pws.length) return null;
    const isNew = x => ac(x).includes('new-password') || /\bnew|confirm|repeat|retype|again|create|choose/.test(desc(x));
    let p = pws[0], signup = false; const news = pws.filter(isNew);
    if (news.length) { p = news[0]; signup = true; if (news.length >= 2 && news[0].value !== news[1].value) return null; }
    else if (pws.length >= 2 && pws[pws.length - 1].value === pws[pws.length - 2].value) { p = pws[pws.length - 2]; signup = true; }
    let user = ''; const pair = fields().find(f => f.pass === p) || fields().find(f => pws.includes(f.pass) && f.user);
    if (pair && pair.user) user = pair.user.value;
    if (!user) { const u = [...scope.querySelectorAll('input')].find(c => (typeOf(c) === 'email' || ac(c).includes('username') || /user|mail|login/.test(desc(c))) && c.value && visible(c)); if (u) user = u.value; }
    return { username: user, password: p.value, signup: signup };
  }
  HK.captured = captured;
  // a "username first" page that's sent: remember the username for the password page (for saving)
  function usernameStep(form) {
    const f = fields(); if (f.length !== 1 || f[0].pass || !f[0].user || !f[0].user.value) return null;
    if (form && f[0].user.form !== form) return null;
    return f[0].user.value;
  }
  HK.usernameStep = usernameStep;
  // the extension's settings (popup): suggestions on / off
  if (api && api.storage && api.storage.local) {
    try { api.storage.local.get({ inline: true }, s => { UI.inline = !s || s.inline !== false; }); } catch (e) { }
    try { api.storage.onChanged.addListener((c, area) => { if (area === 'local' && c.inline) { UI.inline = c.inline.newValue !== false; if (!UI.inline) close(); } }); } catch (e) { }
  }
  if (api && sameOriginAsTop()) {
    const sent = (c) => send({ type: 'submitted', username: c.username, password: c.password, signup: c.signup });
    document.addEventListener('submit', e => {
      if (!e.isTrusted) return; const c = captured(e.target); if (c) { sent(c); return; }
      const u = usernameStep(e.target); if (u) send({ type: 'username-step', username: u });
    }, true);
    document.addEventListener('click', e => {
      if (!e.isTrusted) return; const b = e.target.closest && e.target.closest('button,input[type=submit]'); if (!b) return;
      const form = b.form || b.closest('form'); if (form || b.type === 'submit' || b.type === '') { const c = captured(form); if (c) { sent(c); return; } const u = usernameStep(form); if (u) send({ type: 'username-step', username: u }); }
    }, true);
    // suggestions: on focus (a real one) and on a click into the box
    document.addEventListener('focusin', e => { if (!e.isTrusted) return; const t = e.target; if (t && (t.tagName === 'INPUT' || t.tagName === 'SELECT' || t.tagName === 'TEXTAREA') && t !== UI.field) { close(); if (t.tagName !== 'SELECT') open(t, false); } }, true);
    document.addEventListener('mousedown', e => { if (!e.isTrusted) return; const t = e.target; if (t === UI.field) return; if (t && t.tagName === 'INPUT' && document.activeElement === t && !UI.host) open(t, false); }, true);
    document.addEventListener('focusout', e => { if (!e.isTrusted || e.target !== UI.field) return; setTimeout(() => { if (UI.field && document.activeElement !== UI.field) close(); }, 150); }, true);
    document.addEventListener('keydown', e => {
      if (!UI.host || e.target !== UI.field) return;
      if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); close(); return; }
      if (!e.isTrusted) return;
      if (e.key === 'ArrowDown' && UI.rows.length) { e.preventDefault(); highlight((UI.sel + 1) % UI.rows.length); }
      else if (e.key === 'ArrowUp' && UI.rows.length) { e.preventDefault(); highlight((UI.sel - 1 + UI.rows.length) % UI.rows.length); }
      else if (e.key === 'Enter' && UI.sel >= 0 && UI.rows[UI.sel] && UI.rows[UI.sel].action) { e.preventDefault(); e.stopPropagation(); pick(UI.sel); }
      else if (e.key === 'Tab') close();
    }, true);
    window.addEventListener('resize', place); window.addEventListener('scroll', place, true);
    scan(); let pend = 0; new MutationObserver(() => { if (!pend) pend = setTimeout(() => { pend = 0; scan(); }, 250); }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['style', 'class', 'hidden', 'aria-hidden', 'type'] });   // v1.11: a 2FA step shown by CSS (no new page) too
  } else if (api && secure()) {
    // v1.11: a frame of another origin on an https page: only its 2FA box (the extension answers only for a frame of the same site)
    document.addEventListener('focusin', e => { if (!e.isTrusted) return; const t = e.target; if (t && t.tagName === 'INPUT' && t !== UI.field && otpFields().includes(t)) { close(); open(t, false); } }, true);
    document.addEventListener('focusout', e => { if (!e.isTrusted || e.target !== UI.field) return; setTimeout(() => { if (UI.field && document.activeElement !== UI.field) close(); }, 150); }, true);
    scan(); let pend = 0; new MutationObserver(() => { if (!pend) pend = setTimeout(() => { pend = 0; scan(); }, 250); }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['style', 'class', 'hidden', 'aria-hidden', 'type'] });
  }
  if (window.__hallowKeysTest) window.__hallowKeysTest(HK);
})();
