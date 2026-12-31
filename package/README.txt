HALLOW KEYS - your passwords, on your PC

Not audited by security experts: keep using a tried-and-tested password manager for anything that
matters, and keep backups.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)
4. Pick a master password and print your Emergency Kit (or click "Open a synced vault" if you use Keys on another PC).

WHAT'S NEW IN 2.35.1
- The numbers next to your folders are no longer cut off when the list has a scrollbar.

WHAT'S NEW IN 2.35 - A NEW LOOK
- Neutral black or clean white, rounder corners, and the pages as icons in a slim bar on the left (hover for the name).
  More tools, Settings and Lock are at the bottom of the bar. Your vaults, folders, tags and smart views have their own
  slim column on the Vault page. A small number on an icon says how many things need you. Nothing else changed.

WHAT'S NEW IN 2.34
- Switches, tabs and option buttons work for screen readers and other accessibility tools (before, they only looked switched: nothing was saved).

WHAT'S NEW IN 2.33 - FOLDER LOOKS AND FIELD ORDER FROM YOUR PHONE
- With Hallow Keys for Android 1.22 your phone can give a folder a colour and an icon (the same ones as here) and put
  your own fields on an item in another order. They reach this PC through your sync folder like every other change
  from the phone, are checked first, and show in Activity. A newer change made on a PC wins over an older one from the
  phone. Hallow Keys 2.32 and older can't take them, so your phone only offers them once your PCs have 2.33.

WHAT'S NEW IN 2.32 - LOGOS EVERYWHERE, 2FA CODES FILLED EVERYWHERE, MASKED EMAILS
- Every autofill list shows the site's logo: the extension's suggestions and popup (now with "Search all logins"),
  Hallow Browser's list (Hallow Browser 1.30), Quick search and the Authenticator. With Site icons on, each icon is also
  kept on the login and synced, so your other PCs and your phone show it.
- 2FA codes go in by themselves in many more places: six separate digit boxes, a 2FA step that appears in the same page
  (a UGREEN NAS), a 2FA box in a frame of the same site. A code about to change waits for the next one. Settings >
  Autofill and autosave > "Fill 2FA codes automatically" (off: a one-click "Fill 2FA code" instead). Never another
  site's code, never on a public http page.
- Your NAS, router or home server: its login matches only its exact address and port. On plain http the 2FA code goes
  in only after you said "Allow on this local device" once.
- "Open and fill" on a login's website opens the site and fills its sign-in page once.
- Masked email addresses with Hallow Email 2.1: "Use a masked email" on sign-up forms; the login keeps the address.
- Browser extension 1.11.0: reload it on your browser's extensions page after updating.

WHAT'S NEW IN 2.31 - "NOT ON THIS SITE / APP" FROM YOUR PHONE
- Hallow Keys now takes "Not on this site" and "Not on this app" marks made on your phone (Hallow Keys for
  Android) through the phone's outbox, into the same synced list as Hallow Browser's. The latest change wins, so
  "Offer again" on a PC beats an older phone mark and the other way round.
- A login's details list the sites and apps it isn't offered on, each with "Offer again".
- Each phone change is checked (a login you have, a real site or app, nothing else - never a password) and
  anything else is refused with a reason. Older Hallow Keys versions refuse these changes and keep their list.
- The phone sends them once Hallow Keys for Android is updated; until then it keeps its own marks as before.

WHAT'S NEW IN 2.30 - A SMARTER AUTOFILL LIST IN HALLOW BROWSER (with Hallow Browser 1.29)
- Hallow Browser can search all your logins from its Hallow Keys list (titles, usernames, websites - never a
  password). Only while Keys is unlocked; Settings > Developer tools > Activity says when it searched, never what for.
- A login saved for another site can be filled after you say yes in Hallow Browser ("This login is saved for X.
  Fill it on Y?") - secure (https) pages only, never into a frame, never signed in by itself. Keys doesn't add the
  site to the login; Hallow Browser offers "Also use this login on <site>" afterwards.
- "Show in Hallow Keys" opens Keys at that login.
- "Not on this site": Hallow Browser stops offering one login on one site. The login's details list those sites
  with "Offer again". Synced with your other PCs; older Hallow Keys versions and the phone keep it untouched.

WHAT'S NEW IN 2.29 - THE WALLET
- A new Wallet page (in the sidebar, under Authenticator): your payment cards (last 4 digits, expiry, network
  logo), loyalty and membership cards, gift cards, passes and tickets, and ID or insurance cards - each drawn as
  a card in its brand's colour (a built-in table, the front photo's colour or the folder's).
- Click a card: its barcode large on white (QR, Code 128, EAN-13, UPC-A, Code 39, PDF417, Aztec, Data Matrix)
  and "Show number large" for typing it at the till.
- Gift cards keep their balance: Spent... and Add money... change it and keep a history ("Spent $8.20 - Coffee").
- Add a card by typing it, from a picture of its QR code, or import an Apple Wallet pass (.pkpass) - drag it onto
  the Wallet page.
- Reminders: cards 30 and 7 days before they expire, gift cards running low (counts only).
- Hallow Keys for Android 1.12 has the Wallet too, and its changes come back to this PC.
- Paying by tapping your phone at a till isn't possible here - that needs your bank's card network (Google Pay,
  Samsung Pay or Apple Pay).

WHAT'S NEW IN 2.28 - A MUCH SMARTER ORGANIZE FOR ME, AND FOLDER COLOURS AND ICONS
- Organize for me knows 19 kinds of site (new: Developer & cloud, Work & productivity, Learning, Security & identity,
  Food & delivery, Health, Government & taxes, Utilities & telecom, Rent & home, Cars & transport, Kids & family,
  Crypto) from a built-in list of about 2,000 sites - MongoDB, Pluralsight, Aura, Bilt and many more. Nothing is
  looked up online.
- It uses your own folders ("Dev", "School", "Bills"...) and learns from what you already filed.
- One card per folder: change its name before applying, select or deselect all, see why each item goes there.
  "Leave the rest" lists what it isn't sure about, with Move to folder... for each (or several ticked).
- Folders can have a colour and an icon: right-click a folder > Colour and icon..., or pick them in New folder.
  They sync to your other PCs. Hallow Keys for Android doesn't show them yet.

WHAT'S NEW IN 2.27 - GET A NEW SECRET KEY
- If someone may have seen your Secret Key (a photo, a screen share): Settings > Security > Get a new Secret Key.
  Type your master password; a copy of your vault as it was is kept on this PC, the vault gets a new Secret Key
  (items, master password and Windows Hello stay the same) and the new Emergency Kit opens - print it.
- The old Secret Key stops opening your vault on this PC and in your sync folder. Your recovery code keeps working
  (tick "Also make a new recovery code" if the photo showed your whole Emergency Kit).
- Backups made before still open with the old key and your master password: the page after it offers "Back up now
  with the new key", then "Delete the older backups..." (listed, asked first).
- Your other PCs and your phone (Hallow Keys for Android 1.10) ask "Your Secret Key changed on another PC - type or
  scan the new one" the next time they sync; until then they keep working and sync waits.
WHAT'S NEW IN 2.26.4 - YOUR PHONE ALWAYS HAS AN OUTBOX FILE TO PICK
- With sync on, Hallow Keys now keeps "Hallow Keys phone outbox.hkoutbox" waiting in your sync folder (made at
  unlock, after a sync or after moving sync, only when there's none). On the phone, tap Pick the outbox file and
  choose it - not vault.hkvault. A phone's own outbox is never touched.
- Settings > Sync > Changes from your phone names the file and says whether it's waiting for a phone or used by one,
  with "Make a new outbox file" for another phone. Set up a phone's step 5 always names it.

WHAT'S NEW IN 2.26.3 - QUESTIONS INSIDE THE APP
- Every question and message (delete for good, empty trash, exports, a new recovery code and the rest) is now
  Hallow Keys' own dialog: the window dims and a card asks, in light and dark - no more plain Windows boxes.
- Buttons say what they do ("Delete for good" / "Cancel") instead of Yes / No. The safe one is focused, so Enter
  or Esc never deletes anything by accident; permanent actions are red. The questions themselves are unchanged.

WHAT'S NEW IN 2.26.2 - A BETTER-LOOKING AUTHENTICATOR
- Each 2FA code is a card: the site's icon, the name and account, the code in big grouped digits with a Copy
  button, the next code in the last 10 seconds and a bigger countdown ring (amber in the last 5 seconds).
- "Hide codes" is a real on/off switch (remembered) and "+ Add code" opens the add menu (it used to show as an
  empty orange pill). Favourites sit on top with a star; arrow keys move between codes and Enter copies.

WHAT'S NEW IN 2.26.1 - PASSWORD CHANGE PAGES
- With Hallow Browser 1.28.4: after you change a password on a page without a username box (like Google's
  change-password page), the browser asks "Update the password for <username> on google.com?" - Hallow Keys
  lists that site's logins (names only), updates the one you pick and keeps the old password in its history.

WHAT'S NEW IN 2.26 - WHAT IF I LOSE ONEDRIVE?
- Off-PC backup (Settings, and Don't lose access): pick a USB drive (known by its serial number, whatever its
  letter), your NAS or any folder. Whenever it's plugged in or reachable, Hallow Keys quietly writes a dated copy of
  your vault - still encrypted, exactly as on this PC - checks it, and keeps the newest 10. Back up now any time;
  never during a game. After 30 days without one, Don't lose access says it's due.
- Move sync to another folder (Settings > Sync): if you lose OneDrive, pick Google Drive, Dropbox, your NAS or a USB
  stick. Hallow Keys copies its sync files there, checks them, switches, and tells you what to do on your phone. The
  old folder is left as it is - nothing is deleted.
- Restore from a backup on the first screen: a backup from your USB drive or NAS becomes this PC's vault (master
  password + Secret Key, or your recovery code) - for a new PC or after losing everything.
- Don't lose access has 4 steps now, and the Emergency Kit has Print and Save as PDF. Keep it on paper or a USB
  stick in a drawer - not in OneDrive.
- Hallow Hub's checkup sees whether your only copy outside this PC is OneDrive, and its Open button goes straight
  to Don't lose access.

WHAT'S NEW IN 2.25 - AN AUTHENTICATOR IN HALLOW KEYS (WITH HALLOW KEYS FOR ANDROID 1.9)
- Authenticator (in the sidebar): every 2FA code in your vault in one list - the code, a ring counting down, the
  name and account, search, favourites on top. Click a code to copy it; the next code shows in the last 10 seconds;
  "Hide codes" shows dots until you click.
- 2FA codes without a login: Add a code - scan the QR code on your screen, a copied QR picture, an otpauth:// link
  or the setup key. They sync, go to the Trash like any item and show on your phone (Hallow Keys for Android 1.9 can
  add and change them too). Steam Guard codes stay in the Steam app.
- Import from Hallow Authenticator (its backup file and password) or a Google Authenticator export: each code goes
  into its login, the rest become 2FA codes on their own; codes you already have are left alone.
- Hallow Browser 1.28.3 shows which saved website matched ("microsoft.com - saved for chatgpt.com"), and Organize
  for me says when a merge would add another site to a login.
- Hallow Keys 2.24 still opens the vault (it shows a 2FA code on its own as a plain item with its code) and refuses
  the phone's new codes with a reason the phone shows.

WHAT'S NEW IN 2.24 - YOUR PHONE DOES MORE (WITH HALLOW KEYS FOR ANDROID 1.8)
- Passkeys made on your phone: Hallow Keys for Android saves the passkeys sites and apps ask for, and this PC checks
  each one (the site, the ids, the key pair) before it joins your vault - then your browsers here can use it too.
- Wi-Fi networks, passports, bank accounts and the other kinds (not SSH keys or crypto wallets) can be added on the
  phone, and your own fields can be added to any item there.
- "Not a website" (Fix missing websites) is kept in the vault: your PCs and your phone share one list. This PC's old
  list moves in at the next unlock.
- Sites that share one passkey across their domains: the lists this PC checked are kept in the vault so the phone (no
  internet) can use them too - Passkeys on Windows > On your phone.
- Older Hallow Keys (2.23 and before) still open the vault as it is and refuse the phone's new changes with a reason.

WHAT'S NEW IN 2.23 - FIX MISSING WEBSITES
- Logins with only a name (for example from a NordPass import) don't fill in your browser. "Fix missing websites"
  lists them all with a website already filled in, how sure Hallow Keys is (Sure / Likely / Not sure) and why
  ("From the title", "From your notes", "Known name: Netflix"). Change any of them, Skip some, mark Wi-Fi and the like
  "Not a website" (never asked again), then Apply all. Undo puts them all back.
- Open it from the card on the Vault page, SMART > Missing website or Password Health.
- All offline: about 1,500 popular sites are built in, plus the title, website fields, your notes, other logins with
  the same name and your work email's domain. Nothing is looked up online.
- Learn as you go: when you sign in with a login that has no website, or open the extension on a page one of them
  points to, the extension asks once "Add example.com to <login>?" - Add / Not now / Never for this login. Only the
  secure (https) page you're on, only when you click Add. Turn it off in Autofill and autosave.
- Reload the browser extension after updating (it's now 1.10.0).

WHAT'S NEW IN 2.22 - SCAN THE 2FA QR CODE ON A PAGE
- On a site's 2FA setup page, click the Hallow Keys extension (or the key in Hallow Browser 1.24) and pick
  "Scan QR code on this page". Hallow Keys reads the QR code itself, on this PC, and asks which login it is for (the
  one whose username matches first, any other login for the same site, or a new login).
- The key goes into the login with a normal save; a login that already had a different key asks first and keeps the
  old one as an "Old 2FA key" field. Then the popup shows the current code to type into the site, with Fill it.
- Only on secure (https) pages, the top page only, only while Hallow Keys is unlocked and with 2FA codes and logins
  allowed in Autofill and autosave. The extension never sees the secret; nothing about a scan is logged or saved.
- In the app: a login's editor has "Scan QR from screen" and "Use a copied QR picture" under the 2FA box.
- Passkeys made on your phone (Hallow Keys for Android 1.5) arrive through the sync folder, after their key pair, site
  name and id are checked; an older passkey for the same account goes to the Trash. Set up a phone now says to tap
  Scan Secret Key on the phone (or paste it).
- Reload the browser extension after updating (it's now 1.9.0).

WHAT'S NEW IN 2.21 - PHONE EDITING WITH ONEDRIVE AND GOOGLE DRIVE
- Their Android apps only let other apps open single files, so a phone that picked vault.hkvault couldn't send changes
  (they waited on the phone). Now each phone has one outbox file in your sync folder: Settings > Sync > Set up a phone
  makes "Hallow Keys phone outbox.hkoutbox" next to vault.hkvault, and on the phone (Hallow Keys for Android 1.4) you
  tap Pick the outbox file and choose it - once.
- Hallow Keys on your PC applies the changes in it exactly as before (checked, in order, each once, a snapshot first)
  and never changes or deletes the phone's outbox. Half-synced files wait; anything that doesn't check out is set aside.
- Settings > Sync lists each phone and how its changes arrive, and outbox files waiting for a phone.
WHAT'S NEW IN 2.20 - EDIT FROM YOUR PHONE, THROUGH YOUR SYNC FOLDER
- With Hallow Keys for Android 1.3: add logins, notes, cards and contact info on the phone, change any field it shows,
  move items to the Trash and back, and save logins from other apps and websites.
- The phone never rewrites your vault. Each change is a small sealed file in your sync folder that only your vault's
  key can make; Hallow Keys on your PC checks it, applies it with the same rules as between your PCs (both versions
  kept if it changed on the PC too), keeps a snapshot first, and lists it in Activity ("from Pixel 8").
- Settings > Sync > Changes from your phone: on by default; shows the last change applied and, quietly, anything set
  aside because it didn't check out.
- Settings > Sync > Set up a phone: your Secret Key as a QR code (after your master password) - never the master password.

WHAT'S NEW IN 2.19 - STRONGER MASTER PASSWORDS, READABLE PASSWORDS, GENERATOR HISTORY
- New master passwords need 12+ characters with letters, a number and a symbol (a live checklist shows what's missing).
  Existing vaults keep working; a weaker master password gets one quiet reminder card (Not now = 7 days).
- Passwords shown in clear use a monospace font with digits and symbols in their own colours (0/O and 1/l/I can't be confused).
- Generator > History: every generated password you copy or use, with where it went - masked, eye to show, copy, delete,
  Clear history. Kept encrypted in your vault and synced; the last 100 by default.

WHAT'S NEW IN 2.18.1 - HALLOW'S OWN WORDING AND A GUARD FOR YOUR REAL VAULT
- Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About
- Version numbers show in full (2.18.1)
- Safety: test builds can never open your real vault - only the installed Hallow Keys uses your vault folder

WHAT'S NEW IN 2.18 - RECOVERY AND OTHER DIALOGS ALWAYS FIT THE SCREEN
- The Emergency Kit / recovery sheet pop-up - and every other dialog in Keys - is never bigger than your screen
  (the monitor it opens on, without the taskbar, at that screen's scaling) and opens centred on it. The title and
  the buttons (Print, I've saved it, OK, Cancel...) always stay visible; anything that doesn't fit scrolls.
- The Emergency Kit pop-up is more compact (the Secret Key and recovery code in one block; the whole kit, as it
  prints, one click away), so it fits a 1080p screen at 100-150% without scrolling. The printed kit is unchanged.

WHAT'S NEW IN 2.17 - A CLEANER, CALMER LOOK
- A cleaner, calmer look matching Hallow Hub: a quieter sidebar (tools you use now and then are under More tools;
  Settings and Lock now stay at the bottom), simpler tabs and list rows, quieter buttons, themed radio buttons and
  tick boxes, slimmer scroll bars - in light and dark mode.
- The Don't lose access card is still the first thing you see. Nothing about encryption, sync or autofill changed.

WHAT'S NEW IN 2.16 - MORE CONTROL OVER AUTOFILL, CLIPBOARD AND UNLOCK
- Settings > Locking: clear copied passwords after 10 s, 20 s (default), 1 minute or 5 minutes.
- Autofill and autosave (sidebar): turn filling of logins, 2FA codes, cards and contact info on or off (contact info
  is new and off by default), and whether the extension offers to save new logins or update changed passwords.
- Instant login (off by default): fill and sign in with one click, on logins you allow (or all sites) - only on the
  login's own secure site, never in a frame or on a page with more than one password box.
- Two-step unlock (Settings > Windows Hello, off by default): master password, then Windows Hello. Your recovery code
  still works, and without Windows Hello Keys asks for the recovery code instead - you can't be locked out.
- Reload the browser extension after updating (it's now 1.8.0).

WHAT'S NEW IN 2.15 - LOGOS FOR POPULAR SITES, AND ORGANIZE FOR ME
- Built-in logos for about 125 well-known services (Steam, Xbox, PlayStation, Discord, Google, Microsoft, PayPal,
  GitHub...) - part of the app, nothing fetched or sent. Logins without a website get theirs from the name, and the
  item asks "Add the website steampowered.com?" - it only changes when you click Add.
- Organize for me (sidebar): folders by kind of site (Gaming, Social, Email, Money...), websites for logins that have
  none, and duplicates to merge without losing anything (the extra copies go to the Trash). Tick what you want, click
  Apply selected - Undo puts it all back.
- SMART in the sidebar: Recently used, Missing website, Duplicates, Not in a folder. A Sort menu that is remembered,
  Remove tag for ticked items, and "Put in Gaming?" after you save a new item without a folder.

WHAT'S NEW IN 2.14 - DON'T LOSE ACCESS
- A safety checklist (sidebar > Don't lose access, and a card on the Vault page): recovery code saved (type 4 of
  its characters, or mark your printed Emergency Kit), a backup or sync on, and the Emergency Kit printed.
  A quiet reminder at most once a day until all three are done (never during a game), then never again.
- Automatic encrypted backups, on by default: a dated copy of your vault when it changed, at most once a day.
  Pick a folder on another drive, a USB drive or your NAS (not Documents: Windows' ransomware protection can
  block it). "Test restore" checks the newest backup opens.
- After a NordPass import: what was in the file and what is in Hallow Keys (by type, 2FA, no password).
  Keep NordPass for about a month before you delete it.
- Fixed: a vault unlocked without typing (Windows Hello) on a long-idle PC no longer locks again at once.

WHAT'S NEW IN 2.13 - PASSKEYS IN HALLOW BROWSER
- Hallow Browser 1.15 hands websites' passkey requests to Hallow Keys - no extension needed there. Its prompt
  (under the address bar) saves a passkey in your vault, signs in with one, or hands the request to Windows.
- Keys checks that the other end of its private link really is Hallow Browser, with the same rules as for the
  extension: secure (https) pages, the passkey's own site (or Microsoft-style related sites), nothing while locked.
- The Passkeys on Windows page explains it.

WHAT'S NEW IN 2.12 - PASSKEYS ON WINDOWS
- Your Microsoft account's passkey works through Hallow Keys: Microsoft signs you in on login.live.com with
  passkeys of login.microsoft.com; Keys now allows that after checking Microsoft's own published list of its
  sign-in sites (the same "related origins" check Chrome and Edge make). Reload the extension after updating.
- New page in the sidebar: Passkeys on Windows - where Keys answers passkey requests, adding a passkey to your
  Microsoft account, handing a sign-in to your phone (Windows' QR code), and why Keys isn't in Windows 11's own
  passkey list yet (Windows only accepts packaged, signed apps there).
- The extension shows "Use another device" first when a site asks for a security key or your phone.

WHAT'S NEW IN 2.11 - HALLOW AUTHENTICATOR
- Move (or copy) your 2FA codes to Hallow Authenticator on your phone: Settings > Hallow Authenticator > Send my 2FA
  codes to my phone. Scan the code Keys shows with the app (needs Hallow Remote 1.19 with HTTPS). End-to-end sealed;
  after a move Keys stops filling those codes and shows "On your phone" - password and code on different devices.
- Optional PC mirror (off by default): read-only codes the phone sends, shown only while Keys is unlocked.
- Lost both the master password and the recovery code? The lock screen has "Lost both? Start over": type ERASE and
  the old vault is moved (not deleted) into %APPDATA%HallowKeysabandoned-<date>, sync / Windows Hello / phone copy
  are turned off (your sync folder is left alone), and you create a new vault.

WHAT'S NEW IN 2.10 - LIGHT MODE READABILITY FIXES
- In the light look text reads clearly whatever your Hallow accent: buttons in a light
  accent like violet use a slightly deeper shade, the selected item's highlight is lighter so its
  grey text reads, and off switches and empty tick boxes have clearer outlines. Dark is unchanged.

WHAT'S NEW IN 2.9 - LIGHT AND DARK MODE
- A light look as well as the dark one. It follows Hallow Toolkit's switch (Light / Dark / Same as
  Windows), live; Settings > App > Look picks Light or Dark for Hallow Keys alone.

WHAT'S NEW IN 2.8 - PASSWORD HEALTH FOR HALLOW GUARD
- Hallow Guard 1.1's one safety score can include your passwords: while unlocked, Hallow Keys
  puts COUNTS ONLY in its status file (how many logins are weak, reused, leaked, on a breached
  site or missing 2FA, and the Password Health score). Never a name, address or password.
  While locked it reports the last counts and how old they are.

WHAT'S NEW IN 2.7 - PHONE, PROPERLY
- With Hallow Remote 1.12, the phone's Keys tab can edit: turn on "Let the phone edit" (Settings > App, under the phone
  copy; off by default). Add, edit, move to the trash, generate passwords, 2FA keys, folders and vaults.
- Each change is sealed on the phone with your phone key and checked by Hallow Keys before anything changes. If the item
  changed on the PC meanwhile, the phone's version is kept as a "(conflict copy from phone)". Passkeys, SSH keys and
  wallets stay view-only. The PC has to be unlocked.
- Settings > Activity lists every phone change; "Undo phone changes" restores the snapshot from just before them.
- Share > As a one-time Hallow Remote link: opens once, in a browser, with a passphrase.

WHAT'S NEW IN 2.6 - DEVELOPER TOOLS
- Settings > Developer tools (both off until you turn them on, only while Hallow Keys is unlocked):
- SSH agent: tick the SSH keys to offer; Windows' ssh, ssh-add, ssh-keygen and git find them on Windows' standard agent pipe.
  Every use asks first (a small prompt naming the program and key, optional "don't ask again for N minutes", or Windows Hello).
  Ed25519, RSA and ECDSA keys in OpenSSH format without a passphrase. If Windows' OpenSSH Authentication Agent service is
  running, Hallow Keys uses its own pipe instead and shows the line to point ssh at it (it never changes the service).
- Git: git config --global core.sshCommand C:/Windows/System32/OpenSSH/ssh.exe ; for signed commits also gpg.format ssh,
  gpg.ssh.program C:/Windows/System32/OpenSSH/ssh-keygen.exe, user.signingkey "key::<public key line>", commit.gpgsign true.
- Command line (hk.exe in Hallow Keys' folder): hk --get "<item>" [--field ...], hk --env <template> [--out <new file>]
  ({{hk:item/field}} placeholders), hk --run -- <command> (variables set to hk:item/field are filled in). Each use asks first.
  Exit codes: 0 ok, 1 usage, 2 not running, 3 locked, 4 not found, 5 not allowed, 6 turned off, 7 other.

WHAT'S NEW IN 2.5 - EMERGENCY ACCESS
- The Emergency Kit is a full sheet now: Secret Key, recovery code, blanks to fill in, and plain-language restore steps.
- Emergency packages (Sharing > Emergency access): an encrypted copy of the vaults you pick that only a trusted contact's
  Hallow Keys can open - and, if you tick it (on by default), only together with your recovery code. They open it with
  "Open an emergency package". It's a copy as of today: make a new one now and then.
- Not possible without a server: "release to my contact after N days unless I say no". Hallow Keys has no server.

WHAT'S NEW IN 2.4 - SHARING (NO SERVER)
- New Sharing page. Your member card (a short code with a fingerprint) is what others need to add you.
- Shared vaults: one file in a folder you share with family or a team (shared OneDrive/Dropbox folder, NAS). Each member runs
  their own Hallow Keys; everything is encrypted to each member's own key. Put items in with Share > Copy into the shared vault.
- Removing a member changes the shared vault's key: they can't read anything new, but may have kept copies of what they saw.
- One item as a file: Share > As an encrypted file - locked with a passphrase, opens until the date you pick. Send the file and
  the passphrase separately. Passkeys can't be shared.

WHAT'S NEW IN 2.3 - PASSKEYS
- Hallow Keys keeps passkeys. When a site asks to make or use one, the browser extension shows Hallow Keys' prompt in the
  corner of the page: Save passkey in Hallow Keys, pick one of yours, or "Use another device or the browser's own".
  Sites with passkey autofill get your passkeys at the top of the suggestions under the username box.
- RELOAD THE EXTENSION after updating (it's 1.6 now): your browser's extensions page > Hallow Keys > Reload.
- Passkeys are on the new Passkeys tab and next to the login for the same site; they sync, go to the trash and are in
  encrypted exports and backups. Their private keys never leave the app (not shown, copied, in CSV exports or the phone copy).
- Locked: the prompt offers to open Hallow Keys and carries on once it's unlocked. Windows Hello unlock on: Windows Hello is
  asked first. Importing passkeys from other password managers isn't possible yet (the standard for it isn't final).
- Update every PC that syncs to 2.3 before saving passkeys.

WHAT'S NEW IN 2.2 - EVERY BROWSER
- Connect browsers (Browser page) now also covers Opera, Opera GX, Vivaldi, Arc, Chromium and Yandex, next to Chrome, Edge,
  Brave and Firefox - set up only where each browser actually looks (Opera, Opera GX, Vivaldi and Arc use Chrome's link).
- The Browser page lists every browser: installed or not, connected or not, and its extensions page. After installing a new
  browser, click Connect browsers again.
- Load the extension in any of them: open its extensions page (chrome://, edge://, brave://, opera://, vivaldi://, arc:// or
  browser://extensions), turn on Developer mode, Load unpacked, pick the extension folder next to HallowKeys.exe.
- The store folder has ready-to-upload zips for the Chrome Web Store and Firefox Add-ons, a draft listing and privacy policy -
  nothing has been published; see the README on GitHub for what publishing needs (a developer account, Chrome's $5 fee...).

WHAT'S NEW IN 2.1 - NORDPASS LOOK, PLUS VAULTS
- A new main screen: search bar (Ctrl+F), Create item, category tabs (All items, Logins, Secure notes, Cards, Contact info,
  Documents, Other) and a table you can sort by Title, Last used, Folder and Modified. Tick boxes (or Ctrl/Shift+click, Space,
  Ctrl+A) to move several items to a folder or vault, tag, favourite or trash them at once. Details open on the right.
- Last used: when a login was filled, copied or opened on its site - kept inside your encrypted vault only.
- Site icons (off by default, Settings > Site icons): each login's icon from its own https site, never through another
  service; otherwise a coloured letter. Kept encrypted next to the vault.
- A Document item type; the Documents tab also shows items with files attached.
- Several vaults: Personal, plus your own (Gaming, Work, Shared...). Switch at the top of the sidebar, move items, export one
  vault, delete a vault to the trash (and restore it). They sync with your other PCs like everything else.
- Travel Mode (Vaults and travel): only vaults marked "Safe for travel" stay on this PC's screen, extension, autofill, phone
  copy and exports until you turn it off with your master password. It hides, it doesn't remove: the hidden items are still
  inside the encrypted vault file on this PC (unlike 1Password, which takes them off the device).
- The vault is upgraded when it's next saved; Hallow Keys 2.0 can't open it afterwards (it says so, and its sync waits instead of
  writing over it), so update every PC that syncs. The 2.0 file is kept next to it as vault.hkvault.format3.bak.

WHAT'S NEW IN 2.0 - SYNC BETWEEN YOUR PCS (NO HALLOW SERVER)
- Settings > Sync: pick a folder that OneDrive, Google Drive, Dropbox, a NAS or Syncthing keeps in step, turn sync on, and your
  PCs share one vault. Changes merge item by item; if the same item changed on two PCs, both versions are kept (one as a
  "conflict copy"). Each PC keeps its own copy and works offline. The sidebar shows "Synced 2 min ago" / "Waiting for OneDrive".
- New vaults get a Secret Key (kept on this PC, printed on the new Emergency Kit) and Argon2id for the master password, so a
  copy of your vault in the cloud can't be cracked by guessing your password. Older vaults keep working - click
  "Upgrade protection" (needed for sync) and print the Emergency Kit.
- Another PC: install Hallow Keys there, click "Open a synced vault", pick the folder, type your master password and Secret Key.
- Your recovery code still opens the vault without the Secret Key.
- Settings > Restore an older version: the last 30 encrypted snapshots on this PC.
- The vault is upgraded when it's next saved; Hallow Keys 1.7 can't open it afterwards (it says so). The 1.7 file is kept next
  to it as vault.hkvault.format2.bak.
WHAT'S NEW IN 1.7 - WATCHTOWER-LEVEL HEALTH
- Password Health has one security score (out of 100, the formula is on the page) and a "Fix these first" list with
  one-click fixes: the site's change-password page, a new password, how to add 2FA, switch to https.
- New checks: sites breached since you set the password, sites that offer 2FA you haven't set up, http addresses,
  expired / expiring items, and old passwords after a period you pick (Settings > Password Health).
- The breached-sites and 2FA lists are public lists downloaded whole - only when you click "Download the lists" (or weekly
  if you turn that on) - and checked on your PC. Nothing about your logins is ever sent.

WHAT'S NEW IN 1.6 - EVERY KIND OF ITEM
- New item types: SSH key (fingerprint worked out; Generate RSA makes a new key), API credential, software licence, bank account,
  passport, driving licence, Wi-Fi network, server / database, membership and crypto wallet (the recovery phrase stays hidden,
  asks before it's shown, isn't searched, and only goes to the phone copy or a CSV export if you allow it).
- Your own fields on any item (text, hidden, web address, date, 2FA, email, phone) and your own templates (Save as template).
- Several websites per login - the browser offers it on each one.
- Expiry dates: an Expiring page, a section in Password Health and a reminder before things run out (Settings > Expiry reminders).
- Your vault is upgraded when it's next saved; Hallow Keys 1.5 and older can't open it afterwards (they say so instead of losing
  anything), so don't go back to an older version.

WHAT'S NEW IN 1.5 - AUTOFILL EVERYWHERE
- Cards and addresses fill in the browser on https pages (a card's security code only after a second click).
- Suggestions show under the box you click into; two-step sign-ins; sign-ups offered for saving; 2FA codes fill on the next page.
- Desktop app autofill (off by default): a shortcut you pick types a login into Steam, Battle.net, Riot Client, Epic, EA app,
  Ubisoft Connect or any program you add under Apps on a login - never into games.
- Firefox: the extension-firefox folder (see FIREFOX below).
- Reload the extension once on your browser's extensions page (it's now 1.5.0).

WHAT'S NEW IN 1.4
- The quick search shortcut is off by default now - turn it on in Settings if you want it.

WHAT'S NEW IN 1.3
- Password history, a trash (30 days to restore), tags, a smarter search and a duplicate finder.
- Encrypted export with its own password, and a plain CSV export (with a strong warning).
- Quick search from anywhere with Ctrl+Shift+Space (change it in Settings).
- The browser extension fills 2FA codes - reload it once on your browser's extensions page.

WHAT'S NEW IN 1.2
- Check for leaked passwords (Password Health).
- A read-only copy on your phone through Hallow Remote (Settings > Phone copy).

WHAT'S NEW IN 1.1
- Browser autofill for Chrome, Edge and Brave (see the Browser page in Hallow Keys).

WHAT'S NEW IN 1.0
- First version.

WHAT IT DOES
- Logins, secure notes, cards and identities, with folders, tags, favourites, search and small files
- SSH keys, API credentials, software licences, bank accounts, passports, driving licences, Wi-Fi networks, servers, memberships
  and crypto wallets; your own fields and templates; expiry dates with reminders
- Quick search from anywhere with Ctrl+Shift+Space (off by default since 1.4 - turn it on in Settings)
- Password history, a trash (30 days to restore) and a duplicate finder
- A password generator, Password Health (a security score; weak, reused, old, leaked, breached sites, 2FA available, http) and 2FA codes
- Check for leaked passwords (Password Health) - only a short hash prefix leaves your PC
- A read-only copy on your phone through Hallow Remote (Settings > Phone copy; needs Remote's HTTPS)
- Import from NordPass (Settings > Export items gives a CSV), other CSV exports and Bitwarden JSON
- Encrypted backups and exports, a plain CSV export (with a warning), a recovery sheet, auto-lock and a clipboard that clears itself
- Browser autofill for Chrome, Edge, Brave and Firefox - logins, 2FA codes, cards and addresses: see the Browser page in
  Hallow Keys (the extension is in the extension folder next to HallowKeys.exe; you load it with Developer mode > Load unpacked)
- Desktop app autofill (off by default): Settings > Desktop app autofill, then add programs under Apps on a login

FIREFOX
Click Connect browsers in Hallow Keys first. To try the add-on: about:debugging > This Firefox > Load Temporary Add-on >
extension-firefox\manifest.json (it lasts until Firefox closes). To keep it, Firefox needs it signed by Mozilla - free, once,
with your own account: addons.mozilla.org/developers > Submit a New Add-on > On your own (unlisted) > upload a zip of the
CONTENTS of extension-firefox > download the signed .xpi > drag it into Firefox. Then about:addons > Hallow Keys > Permissions
> allow it on all websites.

YOUR VAULT
%APPDATA%\HallowKeys\vault.hkvault (the previous save is next to it as .bak). Uninstalling never
deletes it.

CREDITS
Icons: Font Awesome Free 6.7.2 by Fonticons, Inc. (https://fontawesome.com), licensed CC BY 4.0 - see FontAwesome-LICENSE.txt.
Brand logos (2.15): Font Awesome Free 6.7.2 brand icons, CC BY 4.0; the logos are trademarks of their owners.
