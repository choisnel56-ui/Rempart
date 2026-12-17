"use strict";

let state = null;
let dragFrom = -1;

async function load() {
  try { state = await api.state(); } catch { return; } // page ouverte hors de Rempart
  const s = state.settings;
  document.body.classList.toggle("private", state.isPrivate);
  document.getElementById("tag").textContent = state.isPrivate
    ? "Onglet privé : rien de ce que vous faites ici n'est conservé"
    : "Navigation privée et protégée";
  document.getElementById("q").placeholder = `Rechercher avec ${state.searchEngineName} ou saisir une adresse`;
  renderTiles();
  renderChips(s);
}

function renderTiles() {
  const box = document.getElementById("tiles");
  box.replaceChildren();
  if (!state.settings.showShortcuts) return;

  state.shortcuts.forEach((item, i) => {
    const tile = el("a", { class: "tile", href: item.url, title: item.title + "\n" + item.url, draggable: "true" },
      el("span", { class: "face" }, siteIcon(item, 28)),
      el("span", { class: "name" }, item.title),
      el("span", { class: "tools" },
        el("button", { title: "Modifier", onclick: e => { e.preventDefault(); editTile(i); } }, "✎"),
        el("button", { title: "Retirer", onclick: e => { e.preventDefault(); removeTile(i); } }, "✕")));

    tile.addEventListener("dragstart", e => {
      dragFrom = i;
      tile.classList.add("dragging");
      e.dataTransfer.effectAllowed = "move";
    });
    tile.addEventListener("dragend", () => tile.classList.remove("dragging"));
    tile.addEventListener("dragover", e => { if (dragFrom >= 0) { e.preventDefault(); tile.classList.add("drop-target"); } });
    tile.addEventListener("dragleave", () => tile.classList.remove("drop-target"));
    tile.addEventListener("drop", async e => {
      e.preventDefault();
      tile.classList.remove("drop-target");
      if (dragFrom < 0 || dragFrom === i) return;
      const from = dragFrom;
      dragFrom = -1;
      await api.do("moveShortcut", { from, to: i });
      await load();
    });
    box.append(tile);
  });

  box.append(el("a", { class: "tile add", href: "#", onclick: e => { e.preventDefault(); editTile(-1); } },
    el("span", { class: "face" }, "+"),
    el("span", { class: "name" }, "Ajouter")));
}

function renderChips(s) {
  const chip = (on, text) => el("li", { class: on ? "" : "off" }, text);
  document.getElementById("chips").replaceChildren(
    chip(s.httpsOnly, "HTTPS uniquement"),
    chip(s.blockTrackers, "Traqueurs et publicités bloqués"),
    chip(state.info.dnsActive, "DNS chiffré"),
    chip(true, "Fenêtres surgissantes bloquées"),
    chip(!s.rememberPasswords, s.rememberPasswords ? "Mots de passe retenus" : "Aucun mot de passe enregistré"),
    chip(s.clearDataOnExit, s.clearDataOnExit ? "Données effacées à la fermeture" : "Données conservées"));
}

/** Ajoute (index -1) ou modifie un raccourci, dans une petite fenêtre. */
function editTile(index) {
  const item = index >= 0 ? state.shortcuts[index] : { title: "", url: "" };
  const title = el("input", { type: "text", value: item.title, placeholder: "Ex. : Météo" });
  const url = el("input", { type: "text", value: item.url, placeholder: "Ex. : meteofrance.com" });
  const back = el("div", { class: "modal-back" });
  const close = () => back.remove();
  const save = async e => {
    e.preventDefault();
    if (!url.value.trim()) { url.focus(); return; }
    try {
      if (index >= 0) await api.do("editShortcut", { index, title: title.value, url: url.value });
      else await api.do("addShortcut", { title: title.value, url: url.value });
      close();
      await load();
    } catch (err) { toast(err.message, true); }
  };
  back.append(el("form", { class: "modal", onsubmit: save },
    el("h2", {}, index >= 0 ? "Modifier le raccourci" : "Ajouter un raccourci"),
    el("label", {}, "Nom"), title,
    el("label", {}, "Adresse du site"), url,
    el("div", { class: "actions" },
      el("button", { type: "button", class: "btn", onclick: close }, "Annuler"),
      el("button", { type: "submit", class: "btn primary" }, "Enregistrer"))));
  back.addEventListener("mousedown", e => { if (e.target === back) close(); });
  back.addEventListener("keydown", e => { if (e.key === "Escape") close(); });
  document.body.append(back);
  (index >= 0 ? title : url).focus();
}

async function removeTile(index) {
  const removed = state.shortcuts[index];
  await api.do("removeShortcut", { index });
  await load();
  toast(`« ${removed.title} » retiré des raccourcis`);
}

document.getElementById("search").addEventListener("submit", async e => {
  e.preventDefault();
  const q = document.getElementById("q").value.trim();
  if (q) { try { await api.do("go", { q }); } catch (err) { toast(err.message, true); } }
});

window.rempartRefresh = () => { reloadTheme(); load(); };
load();
