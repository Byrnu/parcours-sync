// Aperçu des sets : lecture limitée de la source, recherche, tri et pagination à l’écran (valeurs non conservées).
import { request } from "../api.js";
import { t } from "../i18n/fr.js";
import { EmptyState, html, number, useEffect, useId, useMemo, useRef, useState } from "../ui.js";

/**
 * Nombre de lignes affichées par page.
 */
export const PREVIEW_PAGE_SIZE = 25;
/**
 * Limites de lecture offertes (0 = toutes les lignes, plafonnées par le serveur).
 */
export const PREVIEW_LIMITS = [25, 100, 250, 0];

const durationFormat = new Intl.NumberFormat("fr-CA", { maximumFractionDigits: 1 });
const collator = new Intl.Collator("fr-CA", { numeric: true, sensitivity: "base" });

/**
 * Convertit une valeur de cellule en texte pour l’affichage, la recherche et le tri.
 * @param {*} value Valeur retournée par la source.
 * @returns {string} Texte de la valeur, vide pour une valeur nulle.
 */
const asText = (value) => value === null || value === undefined ? "" : typeof value === "object" ? JSON.stringify(value) : String(value);

/**
 * Lit les lignes d’un set sur la source et conserve l’état de la lecture la plus récente.
 * Une nouvelle lecture annule la précédente.
 * @param {Object} project Définition courante du projet (brouillon inclus).
 * @param {Object} set Set à lire.
 * @returns {Object} État de la lecture et opérations `run` et `reset`.
 */
export function usePreview(project, set) {
  const [state, setState] = useState({ status: "idle", sample: null, error: null, duration: 0, read: 0, forSet: null });
  const pending = useRef(null);
  useEffect(() => () => pending.current?.abort(), []);
  /**
   * Lance la lecture avec la limite demandée.
   * @param {number} limit Nombre de lignes à lire, 0 pour toutes.
   */
  const run = async (limit) => {
    pending.current?.abort();
    const abort = new AbortController();
    pending.current = abort;
    setState((previous) => ({ ...previous, status: "loading", error: null }));
    const started = performance.now();
    try {
      const sample = await request("/api/projects/preview", "POST", { project, set, limit }, abort.signal);
      if (abort.signal.aborted) return;
      setState((previous) => ({
        status: "ready", sample, error: null, duration: (performance.now() - started) / 1000, read: previous.read + 1, forSet: set.id,
      }));
    } catch (error) {
      if (!abort.signal.aborted) setState((previous) => ({ ...previous, status: "failed", error: error.message }));
    }
  };
  /**
   * Oublie la lecture affichée et annule celle en cours.
   */
  const reset = () => {
    pending.current?.abort();
    setState((previous) => ({ status: "idle", sample: null, error: null, duration: 0, read: previous.read, forSet: null }));
  };
  return { ...state, run, reset };
}

/**
 * Choisit le nombre de lignes à lire.
 * @param {Object} props Limite courante, rappel de changement et état d’occupation.
 */
export function LimitPicker({ value, onChange, disabled }) {
  const name = useId();
  return html`<div class="field">
    <span class="field-label" id=${name + "-label"}>${t("previewLimit")}</span>
    <div class="segmented" role="radiogroup" aria-labelledby=${name + "-label"}>
      ${PREVIEW_LIMITS.map((size) => html`<label key=${size} class=${value === size ? "is-active" : ""}>
        <input type="radio" name=${name} checked=${value === size} disabled=${disabled} onChange=${() => onChange(size)}/>
        ${size === 0 ? t("all") : size}
      </label>`)}
    </div>
  </div>`;
}

/**
 * Valeur d’une cellule : nulle en retrait, nombres alignés, texte long tronqué avec infobulle.
 * @param {Object} props Valeur retournée par la source.
 */
function Cell({ value }) {
  if (value === null || value === undefined) return html`<td class="cell-null" title=${t("nullValue")}>∅</td>`;
  const shown = asText(value);
  return html`<td class="preview-cell" title=${shown.length > 36 ? shown : undefined}>${shown}</td>`;
}

/**
 * Navigation entre les pages : première, précédente, saisie directe, suivante, dernière.
 * @param {Object} props Page courante, nombre de pages, intervalle affiché et rappel de changement.
 */
function PreviewPager({ page, pages, from, to, total, onPage }) {
  /**
   * Valide la page saisie et l’applique en la bornant à l’intervalle existant.
   */
  const commit = (event) => {
    const next = Math.min(pages, Math.max(1, Math.trunc(Number(event.target.value)) || page));
    event.target.value = String(next);
    if (next !== page) onPage(next);
  };
  return html`<nav class="preview-pager" aria-label=${t("pagination")}>
    <span class="count" aria-live="polite">${number(from)}–${number(to)} ${t("of")} ${number(total)}</span>
    <div class="actions">
      <button type="button" class="icon-button quiet" aria-label=${t("firstPage")} disabled=${page <= 1} onClick=${() => onPage(1)}>«</button>
      <button type="button" disabled=${page <= 1} onClick=${() => onPage(page - 1)}>${t("previous")}</button>
      <label class="page-jump">${t("page")}
        <input type="number" min="1" max=${pages} key=${page} defaultValue=${page} onBlur=${commit}
          onKeyDown=${(event) => { if (event.key === "Enter") { event.preventDefault(); commit(event); } }}/>
        <span>/ ${number(pages)}</span>
      </label>
      <button type="button" disabled=${page >= pages} onClick=${() => onPage(page + 1)}>${t("next")}</button>
      <button type="button" class="icon-button quiet" aria-label=${t("lastPage")} disabled=${page >= pages} onClick=${() => onPage(pages)}>»</button>
    </div>
  </nav>`;
}

/**
 * Résultat d’une lecture : résumé, recherche dans les lignes lues, tri par colonne et pagination.
 * Le parent change la `key` à chaque nouvelle lecture pour réinitialiser recherche, tri et page.
 * @param {Object} props Lecture reçue du serveur, durée en secondes et indicateur de relecture.
 */
function PreviewResults({ sample, duration, loading }) {
  const [filter, setFilter] = useState("");
  const [sort, setSort] = useState(null);
  const [page, setPage] = useState(1);
  const haystack = useMemo(() => sample.rows.map((row) =>
    ({ row, text: sample.columns.map((column) => asText(row[column])).join("\u0001").toLowerCase() })), [sample]);
  const visible = useMemo(() => {
    const needle = filter.trim().toLowerCase();
    let rows = needle ? haystack.filter((item) => item.text.includes(needle)) : haystack.slice();
    if (sort) {
      rows.sort((a, b) => {
        const left = a.row[sort.column];
        const right = b.row[sort.column];
        if (left == null || right == null) return left == null ? (right == null ? 0 : 1) : -1;
        const order = typeof left === "number" && typeof right === "number" ? left - right : collator.compare(asText(left), asText(right));
        return sort.direction * order;
      });
    }
    return rows;
  }, [haystack, filter, sort]);
  const pages = Math.max(1, Math.ceil(visible.length / PREVIEW_PAGE_SIZE));
  const current = Math.min(page, pages);
  const start = (current - 1) * PREVIEW_PAGE_SIZE;
  const shown = visible.slice(start, start + PREVIEW_PAGE_SIZE);
  /**
   * Fait passer la colonne par les ordres croissant, décroissant puis d’origine.
   */
  const toggleSort = (column) => {
    setPage(1);
    setSort((previous) => previous?.column !== column ? { column, direction: 1 }
      : previous.direction === 1 ? { column, direction: -1 } : null);
  };
  const total = sample.rows.length;

  return html`<div class=${"preview-body" + (loading ? " is-loading" : "")} aria-busy=${loading}>
    <div class="preview-summary" role="status">
      <span><strong>${number(total)}</strong> ${t(total > 1 ? "rowsRead" : "rowRead")}</span>
      <span>${number(sample.columns.length)} ${t(sample.columns.length > 1 ? "columnsCount" : "columnCount")}</span>
      <span>${duration < 1 ? number(Math.max(1, Math.round(duration * 1000))) + " ms" : durationFormat.format(duration) + " s"}</span>
      ${filter.trim() ? html`<span><strong>${number(visible.length)}</strong> ${t("matchFilter")}</span>` : null}
    </div>
    ${sample.truncated ? html`<p class="preview-note" role="status">${t(sample.limit === 0 ? "previewCapped" : "previewMore")}</p>` : null}
    ${sample.path ? html`<p class="muted">${t("firstRowPath")} <code>${sample.path}</code></p>` : null}
    ${sample.errors?.length ? html`<ul class="preview-errors">${sample.errors.map((error, index) =>
      html`<li class="error" key=${index}>${error.message}</li>`)}</ul>` : null}
    ${total === 0 ? html`<${EmptyState} message=${t("previewEmptyResult")}/>` : html`
      <div class="field preview-filter">
        <label for="preview-filter">${t("filterRows")}</label>
        <input id="preview-filter" type="search" value=${filter} placeholder=${t("filterPlaceholder")} autoComplete="off"
          onKeyDown=${(event) => { if (event.key === "Enter") event.preventDefault(); }}
          onInput=${(event) => { setFilter(event.target.value); setPage(1); }}/>
      </div>
      <div class="table-wrap table-scroll">
        <table>
          <thead><tr><th scope="col" class="row-position"><span class="visually-hidden">${t("rowNumber")}</span>#</th>
            ${sample.columns.map((column) => html`<th key=${column} scope="col"
              aria-sort=${sort?.column === column ? (sort.direction === 1 ? "ascending" : "descending") : "none"}>
              <button type="button" class="quiet sort-button" title=${t("sortBy") + " " + column} onClick=${() => toggleSort(column)}>
                ${column}<span aria-hidden="true" class="sort-mark">${sort?.column === column ? (sort.direction === 1 ? "▲" : "▼") : "↕"}</span>
              </button></th>`)}</tr></thead>
          <tbody>${shown.map((item, index) => html`<tr key=${start + index}>
            <td class="row-position">${number(start + index + 1)}</td>
            ${sample.columns.map((column) => html`<${Cell} key=${column} value=${item.row[column]}/>`)}</tr>`)}
            ${shown.length === 0 ? html`<tr><td colspan=${sample.columns.length + 1} class="muted">${t("noMatch")}</td></tr>` : null}
          </tbody>
        </table>
      </div>
      ${visible.length ? html`<${PreviewPager} page=${current} pages=${pages} from=${start + 1}
        to=${start + shown.length} total=${visible.length} onPage=${setPage}/>` : null}`}
    <p class="muted">${t("previewHint")}</p>
  </div>`;
}

/**
 * Zone de lecture d’un set : message d’attente, erreur, ou résultat paginé.
 * @param {Object} props État retourné par `usePreview`, set lu et limite courante.
 */
function PreviewOutput({ preview, set, limit }) {
  const ready = preview.sample && preview.forSet === set.id;
  return html`<div aria-live="polite">
    ${preview.status === "failed" ? html`<p class="error" role="alert">${preview.error}
      <button type="button" onClick=${() => preview.run(limit)}>${t("retry")}</button></p>` : null}
    ${ready ? html`<${PreviewResults} key=${preview.read} sample=${preview.sample} duration=${preview.duration}
      loading=${preview.status === "loading"}/>`
      : preview.status === "loading" ? html`<p class="loading" role="status">${t("previewReading")}</p>` : null}
  </div>`;
}

/**
 * Aperçu intégré à l’éditeur d’un set : limite, lecture et résultat paginé.
 * @param {Object} props Projet et set du brouillon, et valeur qui invalide la lecture affichée.
 */
export function SetPreview({ project, set, resetKey }) {
  const [limit, setLimit] = useState(25);
  const preview = usePreview(project, set);
  useEffect(() => { preview.reset(); }, [resetKey]);
  return html`<div class="stack">
    <div class="preview-controls">
      <${LimitPicker} value=${limit} onChange=${setLimit} disabled=${preview.status === "loading"}/>
      <button type="button" class="primary" disabled=${preview.status === "loading" || !set.sql} onClick=${() => preview.run(limit)}>
        ${t(preview.status === "loading" ? "previewReading" : "preview")}</button>
    </div>
    <${PreviewOutput} preview=${preview} set=${set} limit=${limit}/>
  </div>`;
}

/**
 * Onglet Aperçu d’un projet : choix du set, limite de lecture et résultat paginé.
 * L’état (set et limite) vit dans l’adresse pour pouvoir être partagé et survivre à un rechargement.
 * @param {Object} props Projet du brouillon, set et limite sélectionnés, rappel de changement et routes d’édition.
 */
export function PreviewTab({ project, setId, limit, onChange, setsHref, setHref }) {
  const set = project.sets.find((item) => item.id === setId);
  const preview = usePreview(project, set);
  useEffect(() => { if (set) preview.run(limit); }, [setId, limit]);
  /**
   * Déplace le focus d’un set à l’autre avec les flèches haut et bas.
   */
  const move = (event) => {
    if (!["ArrowDown", "ArrowUp"].includes(event.key)) return;
    const items = [...event.currentTarget.querySelectorAll("button")];
    const next = items[(items.indexOf(document.activeElement) + (event.key === "ArrowDown" ? 1 : -1) + items.length) % items.length];
    event.preventDefault();
    next?.focus();
  };
  if (!project.sets.length) {
    return html`<${EmptyState} message=${t("noSets")}><a class="button primary" href=${setsHref}>${t("sets")}</a></${EmptyState}>`;
  }
  const loading = preview.status === "loading";
  return html`<div class="preview-layout">
    <nav class="panel preview-sets" aria-label=${t("sets")} onKeyDown=${move}>
      ${project.sets.map((item, index) => html`<button type="button" key=${item.id} class="set-pick quiet"
        aria-current=${item.id === setId ? "true" : undefined} onClick=${() => onChange(item.id, limit)}>
        <span class="set-index">${index + 1}</span>
        <span class="set-name">${item.name || t("edit")}</span>
        ${item.mode === "batch" ? html`<small>${t("batch")}</small>` : null}
        ${!item.enabled ? html`<small>${t("inactiveSet")}</small>` : null}
      </button>`)}
    </nav>
    <div class="preview-main">
      ${set ? html`
        <div class="preview-head">
          <h2>${set.name || t("edit")}</h2>
          <a href=${setHref(set.id)}>${t("editSet")}</a>
        </div>
        <code>${set.request.method} ${set.request.path}</code>
        <div class="preview-controls">
          <${LimitPicker} value=${limit} onChange=${(size) => onChange(set.id, size)} disabled=${loading}/>
          <button type="button" class="primary" disabled=${loading || !set.sql} onClick=${() => preview.run(limit)}>
            ${t(loading ? "previewReading" : "previewRead")}</button>
        </div>
        ${set.sql ? null : html`<p class="error" role="alert">${t("previewNoSql")}</p>`}
        <${PreviewOutput} preview=${preview} set=${set} limit=${limit}/>`
        : html`<${EmptyState} message=${t("previewPrompt")}/>`}
    </div>
  </div>`;
}
