"use strict";

let state = null;
const ZOOMS = [50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200];

async function load() {
  try { state = await api.state(); } catch { return; }
  render();
}

/** Enregistre un réglage, puis relit l'état. Rend vrai si l'application l'a accepté. */
async function set(key, value, message) {
  try {
    await api.set(key, value);
    if (message) toast(message);
    await load();
    return true;
  } catch (err) {
    toast(err.message, true);
    await load();
    return false;
  }
}

async function run(cmd, params, message) {
  try {
    await api.do(cmd, params);
    if (message) toast(message);
  } catch (err) { toast(err.message, true); }
  await load();
}

/** Ligne avec un interrupteur. */
function toggleRow(key, label, hint, note) {
  const value = state.settings[key];
  const input = el("input", { type: "checkbox", checked: value, "aria-label": label });
  input.addEventListener("change", () => set(key, input.checked, note && note(input.checked)));
  return el("div", { class: "row" },
    el("div", {}, el("div", { class: "label" }, label), hint ? el("div", { class: "hint" }, hint) : null),
    el("label", { class: "switch" }, input, el("span")));
}

function listItem(icon, title, sub, ...actions) {
  return el("li", {}, icon,
    el("div", { class: "text" }, el("div", { class: "title" }, title), sub ? el("div", { class: "sub" }, sub) : null),
    ...actions);
}

function removeButton(onclick, title = "Retirer") {
  return el("button", { class: "icon-btn", title, onclick }, "✕");
}

function fillList(id, items, emptyText, make) {
  const list = document.getElementById(id);
  list.replaceChildren(...(items.length ? items.map(make) : [el("li", { class: "empty" }, emptyText)]));
}

function render() {
  const s = state.settings;

  // ── Apparence ──
  const themes = [
    ["dark", "Sombre", el("div", { class: "preview dark" }, el("div", { class: "bar" }), el("div", { class: "page" }, el("div", { class: "dot" })))],
    ["light", "Clair", el("div", { class: "preview light" }, el("div", { class: "bar" }), el("div", { class: "page" }, el("div", { class: "dot" })))],
    ["system", "Comme Windows", el("div", { class: "preview system" },
      el("div", { class: "dark" }, el("div", { class: "bar" }), el("div", { class: "page" }, el("div", { class: "dot" }))),
      el("div", { class: "light" }, el("div", { class: "bar" }), el("div", { class: "page" }, el("div", { class: "dot" }))))],
  ];
  // Les aperçus « Comme Windows » reprennent les couleurs sombre et claire.
  document.getElementById("themes").replaceChildren(...themes.map(([key, name, preview]) => {
    preview.querySelectorAll(".dark").forEach(d => d.classList.add("preview", "dark"));
    preview.querySelectorAll(".light").forEach(d => d.classList.add("preview", "light"));
    return el("button", { class: "theme-card" + (s.theme === key ? " selected" : ""), onclick: () => set("theme", key) },
      preview, name);
  }));

  const accents = document.getElementById("accents");
  const known = state.accents.some(a => a.hex.toUpperCase() === s.accent.toUpperCase());
  const picker = el("input", { type: "color", value: s.accent.toLowerCase(), title: "Choisir une autre couleur" });
  picker.addEventListener("change", () => set("accent", picker.value));
  accents.replaceChildren(
    ...state.accents.map(a => {
      const b = el("button", {
        class: "swatch" + (a.hex.toUpperCase() === s.accent.toUpperCase() ? " selected" : ""),
        title: a.name, "aria-label": a.name, onclick: () => set("accent", a.hex),
      });
      b.style.background = a.hex;
      return b;
    }),
    el("label", { class: "custom-color" + (known ? "" : " selected") }, picker, known ? "Autre…" : "Personnalisée"));

  const zoom = document.getElementById("defaultZoom");
  const zooms = ZOOMS.includes(s.defaultZoom) ? ZOOMS : [...ZOOMS, s.defaultZoom].sort((a, b) => a - b);
  zoom.replaceChildren(...zooms.map(z => el("option", { value: z, selected: z === s.defaultZoom }, z + " %")));
  zoom.onchange = () => set("defaultZoom", zoom.value);

  // ── Barre d'outils ──
  document.getElementById("toolbarToggles").replaceChildren(
    toggleRow("showHomeButton", "Bouton Accueil", "Ramène à la page Nouvel onglet."),
    toggleRow("showSaveButton", "Bouton Copier ou enregistrer la page"),
    toggleRow("showBookmarksBar", "Barre de favoris", "Sous la barre d'adresse. Raccourci : Ctrl+Maj+B."),
    toggleRow("showShortcuts", "Raccourcis sur la page Nouvel onglet", "Les tuiles de vos sites préférés."));

  // ── Recherche ──
  document.getElementById("engines").replaceChildren(...state.searchEngines.map(e =>
    el("button", { class: "engine" + (s.searchUrl === e.url ? " selected" : ""), onclick: () => set("searchUrl", e.url, "Moteur : " + e.name) },
      el("span", { class: "radio" }), e.name)));
  const custom = !state.searchEngines.some(e => e.url === s.searchUrl);
  const customUrl = document.getElementById("customUrl");
  if (custom && document.activeElement !== customUrl) customUrl.value = s.searchUrl;
  customUrl.classList.toggle("selected", custom);

  // ── Démarrage ──
  fillList("startupList", s.startupPages, "Aucune page : un nouvel onglet s'ouvre au démarrage.", url =>
    listItem(siteIcon({ url, title: hostOf(url) }, 18), hostOf(url), url,
      removeButton(() => run("removeStartup", { url }))));

  // ── Favoris ──
  fillList("bookmarkList", state.bookmarks, "Aucun favori pour l'instant.", (b, i) => {
    const up = el("button", { class: "icon-btn", title: "Monter", disabled: i === 0, onclick: () => run("moveBookmark", { from: i, to: i - 1 }) }, "↑");
    const down = el("button", { class: "icon-btn", title: "Descendre", disabled: i === state.bookmarks.length - 1, onclick: () => run("moveBookmark", { from: i, to: i + 1 }) }, "↓");
    const rename = el("button", { class: "icon-btn", title: "Renommer" }, "✎");
    const li = listItem(siteIcon(b, 18), b.title, b.url, rename, up, down,
      removeButton(() => run("removeBookmark", { index: i }, `« ${b.title} » retiré des favoris`)));
    rename.addEventListener("click", () => {
      const input = el("input", { type: "text", value: b.title });
      const done = async ok => {
        if (ok && input.value.trim() && input.value.trim() !== b.title) await run("renameBookmark", { index: i, title: input.value.trim() });
        else render();
      };
      input.addEventListener("keydown", e => { if (e.key === "Enter") done(true); if (e.key === "Escape") done(false); });
      input.addEventListener("blur", () => done(true));
      li.querySelector(".text").replaceChildren(input);
      input.focus();
      input.select();
    });
    return li;
  });

  // ── Protection ──
  const forNewTabs = on => "S'applique aux nouveaux onglets";
  document.getElementById("protectionToggles").replaceChildren(
    toggleRow("httpsOnly", "Mode HTTPS uniquement", "Les pages non chiffrées sont refusées, avec une page d'avertissement."),
    toggleRow("blockTrackers", "Bloquer les traqueurs et les publicités", "Selon la liste de blocage ci-dessous."),
    toggleRow("blockYouTubeAds", "Bloquer les publicités YouTube", null, forNewTabs),
    toggleRow("sendGpc", "Envoyer le signal « Ne pas vendre » (GPC)", "Demande aux sites de ne pas vendre ni partager vos données.", forNewTabs),
    toggleRow("secureDns", `DNS chiffré ${state.info.dnsProvider}`,
      "Les adresses des sites sont résolues de façon chiffrée ; AdGuard bloque aussi publicités et hameçonnage dès le DNS.",
      () => "Redémarrez Rempart pour appliquer ce changement"));
  document.getElementById("blocklistInfo").textContent =
    `${state.info.blocklist.toLocaleString("fr-FR")} domaines bloqués.`;

  // ── Exceptions ──
  fillList("blockingExceptions", s.blockingExceptions, "Aucune : le blocage est actif partout.", host =>
    listItem(siteIcon({ url: "https://" + host, title: host }, 18), host, "Traqueurs et publicités autorisés",
      removeButton(() => run("removeException", { kind: "blocking", host }, "Blocage réactivé sur " + host))));
  fillList("httpExceptions", s.httpExceptions, "Aucun.", host =>
    listItem(siteIcon({ url: "http://" + host, title: host }, 18), host, "Connexion non chiffrée acceptée",
      removeButton(() => run("removeException", { kind: "http", host }))));
  fillList("siteZoom", s.siteZoom, "Aucun : toutes les pages utilisent le zoom par défaut.", z =>
    listItem(siteIcon({ url: "https://" + z.host, title: z.host }, 18), z.host, z.zoom + " %",
      removeButton(() => run("removeSiteZoom", { host: z.host }), "Revenir au zoom par défaut")));
  fillList("pinned", s.pinnedCertificates, "Aucun.", host =>
    listItem(el("span", { class: "site-letter" }, "🔒"), host, "Certificat accepté malgré l'avertissement",
      removeButton(() => run("unpinCertificate", { host }))));

  // ── Données ──
  document.getElementById("dataToggles").replaceChildren(
    toggleRow("clearDataOnExit", "Effacer les données à la fermeture",
      "Historique, cookies, cache et données des sites sont effacés quand vous fermez Rempart."),
    toggleRow("keepHistory", "Garder l'historique des pages visitées",
      "Jamais pour les onglets privés. Raccourci : Ctrl+H.",
      on => on ? "" : "Historique effacé"),
    toggleRow("rememberPasswords", "Retenir les mots de passe",
      "Chiffrés sur ce PC, liés à votre session Windows ; conservés même quand le reste est effacé ; jamais en onglet privé."));
  document.getElementById("historyInfo").textContent = !s.keepHistory
    ? "Désactivé."
    : `${state.info.historyCount.toLocaleString("fr-FR")} page(s) — ` +
      (s.clearDataOnExit ? "effacé à la fermeture de Rempart." : "conservé d'une session à l'autre.");

  document.getElementById("importToggles").replaceChildren(
    toggleRow("offerTabImportEveryStartup", "Proposer de reprendre les onglets de Chrome ou Firefox à chaque ouverture",
      "Désactivé : l'import n'est proposé qu'une fois, au premier lancement après l'installation. " +
      "Activé : il est reproposé quand de nouveaux sites sont ouverts dans Chrome ou Firefox."));

  // ── Traduction et mises à jour ──
  document.getElementById("otherToggles").replaceChildren(
    toggleRow("offerTranslation", "Proposer de traduire en français les pages en anglais",
      "Un bouton apparaît sur les pages anglaises. Le texte n'est envoyé à Google Traduction que si vous cliquez."),
    toggleRow("checkUpdates", "Vérifier les mises à jour chaque jour",
      "Le bouton de mise à jour devient orange quand une nouvelle version est disponible."));

  // ── À propos ──
  document.getElementById("about").replaceChildren(
    el("div", {}, el("strong", {}, `Rempart ${state.info.version}`), " — navigateur axé sur la vie privée"),
    el("div", {}, `Moteur web : Microsoft Edge WebView2 ${state.info.engine}`),
    el("div", {}, "Licence MIT — ", el("a", { href: "https://github.com/choisnel56-ui/Rempart" }, "code source sur GitHub")));
}

// ── Boutons fixes ──
document.getElementById("customEngine").addEventListener("submit", e => {
  e.preventDefault();
  const url = document.getElementById("customUrl").value.trim();
  if (url) set("searchUrl", url, "Moteur de recherche personnalisé enregistré");
});
document.getElementById("useOpenTabs").addEventListener("click", () => run("useOpenTabs"));
document.getElementById("importTabs").addEventListener("click", () => run("importTabs"));
document.getElementById("clearStartup").addEventListener("click", () => run("clearStartup"));
document.getElementById("updateBlocklist").addEventListener("click", () => { toast("Téléchargement de la liste…"); run("updateBlocklist"); });
document.getElementById("clearData").addEventListener("click", () => run("clearData"));
document.getElementById("checkUpdates").addEventListener("click", () => run("checkUpdates"));

// Section en cours de lecture, surlignée dans le menu de gauche.
const links = [...document.querySelectorAll("nav a")];
function markCurrent() {
  let current = links[0];
  for (const a of links) {
    const sec = document.querySelector(a.getAttribute("href"));
    if (sec && sec.getBoundingClientRect().top < 120) current = a;
  }
  links.forEach(a => a.classList.toggle("current", a === current));
}
window.addEventListener("scroll", markCurrent, { passive: true });
window.addEventListener("hashchange", markCurrent);

window.rempartRefresh = () => { reloadTheme(); load(); };
load().then(() => {
  if (location.hash) document.querySelector(location.hash)?.scrollIntoView();
  markCurrent();
});
