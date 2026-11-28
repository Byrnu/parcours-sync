// Historique, détail, changements et journal des exécutions.
import { params, request } from "../api.js";
import { t } from "../i18n/fr.js";
import { countKeys, date, EmptyState, Field, html, Metrics, number, PageHeader, Pager, QueryState, safeId, Status, useAction, useEffect, useQuery, useRef, useRunProgress, useState } from "../ui.js";

/**
 * Nombre d’éléments demandé par page d’historique.
 */
const pageSize = 25;
/**
 * Valeurs de filtre acceptées par le contrat d’exécutions.
 */
const statusOptions = ["", "running", "succeeded", "partial", "failed", "cancelled"].map((status) => [status, t(status || "all")]);
/**
 * Construit le chemin HTTP d’une exécution.
 * @param {string} id Identifiant de l’exécution.
 * @returns {string} Chemin relatif.
 */
const runApi = (id) => `/api/runs/${safeId(id)}`;
/**
 * Construit le lien vers le détail d’une exécution.
 * @param {string} id Identifiant de l’exécution.
 * @returns {string} Lien interne avec hash.
 */
const runPage = (id) => `#/executions/${safeId(id)}`;
/**
 * Lien parent commun à l’historique et au détail.
 */
const runParent = [[t("runs"), "#/executions"]];
/**
 * Ajoute le lien vers le run au fil d’Ariane de ses écrans enfants.
 * @param {string} id Identifiant de l’exécution.
 */
const detailParent = (id) => [...runParent, [t("runDetail"), runPage(id)]];
/**
 * Valeurs utilisées lorsque l’utilisateur efface tous les filtres.
 */
const emptyFilters = { status: "", projectId: "", period: "" };
/**
 * Classifications proposées lors de la consultation des changements.
 */
const changeTypes = ["new", "changed", "removed", "failed"];
/**
 * Lit un compteur et adapte la clé de libellé pour le nombre de lignes lues.
 * @param {Object} counters Compteurs reçus de l’API.
 * @param {string} key Clé de compteur affichée.
 * @returns {number} Valeur ou zéro.
 */
const count = (counters, key) => counters?.[key === "readers" ? "rowsRead" : key] ?? 0;
/**
 * Formate un compteur pour une cellule de tableau.
 */
const displayCount = (counters, key) => number(count(counters, key));
/**
 * Additionne les compteurs de sets pour produire un bilan.
 * @param {Object[]} sets Traitements des sets avec leurs compteurs.
 * @returns {Array} Paires libellé-valeur.
 */
const setMetrics = (sets) => countKeys.map((key) => [t(key),
  number(sets.reduce((total, set) => total + count(set.counters, key), 0))]);
/**
 * Calcule la durée terminée dans un format adapté à l’historique.
 * @param {Object} run Exécution avec ses instants de début et de fin.
 * @returns {string} Durée affichée, ou tiret pour une exécution active.
 */
const formatDuration = (run) => {
  if (!run.endedAt) return "—";
  const seconds = Math.max(0, Math.floor((new Date(run.endedAt) - new Date(run.startedAt)) / 1000));
  return seconds < 60 ? `${seconds} s` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;
};

/**
 * Liste les exécutions avec des filtres et une relecture périodique tant qu’un run est actif.
 */
export function RunsPage() {
  const [page, setPage] = useState(1);
  const [filters, setFilters] = useState(emptyFilters);
  const projects = useQuery("/api/projects");
  const days = Number(filters.period);
  const from = days ? new Date(new Date().setHours(0, 0, 0, 0) - days * 86400000).toISOString() : undefined;
  const list = useQuery("/api/runs" + params({ page, pageSize, ...filters, period: undefined, from }));
  /**
   * Change les filtres et revient à la première page.
   */
  const update = (fields) => { setFilters({ ...filters, ...fields }); setPage(1); };
  const byId = new Map(projects.data?.map((project) => [project.id, project.name]));
  const filtered = Object.values(filters).some(Boolean);
  const running = list.data?.items.some((run) => run.status === "running");
  useEffect(() => {
    if (!running) return;
    const poll = window.setInterval(list.refresh, 2500);
    return () => window.clearInterval(poll);
  }, [running, list.refresh]);
  return html`<section class="stack">
    <${PageHeader} section="runs" title=${t("runs")}/>
    <div class="toolbar">
      <${Field} label=${t("project")} value=${filters.projectId} onValue=${(projectId) => update({ projectId })}
        choice=${[["", t("all")], ...(projects.data ?? []).map((item) => [item.id, item.name])]}/>
      <${Field} label=${t("state")} value=${filters.status} onValue=${(status) => update({ status })} choice=${statusOptions}/>
      <${Field} label=${t("period")} value=${filters.period} onValue=${(period) => update({ period })}
        choice=${[["", t("all")], ...[7, 30, 90].map((value) => [String(value), t("days" + value)])]}/>
      ${filtered ? html`<button class="quiet" type="button" onClick=${() => update(emptyFilters)}>${t("clearFilters")}</button>` : null}
    </div>
    <${QueryState} query=${list}>
      ${list.data?.total ? html`<div class="table-wrap table-scroll"><table>
        <thead><tr>${["started", "project", "trigger", "duration", "state"].map((key) =>
          html`<th key=${key} scope="col">${t(key)}</th>`)}</tr></thead>
        <tbody>${(list.data?.items ?? []).map((run) => html`<tr key=${run.id}>
          <th scope="row"><a href=${runPage(run.id)}>${date(run.startedAt)}</a></th>
          <td>${byId.get(run.projectId) ?? "—"}</td><td>${t(run.trigger === "schedule" ? "scheduled" : run.trigger)}</td>
          <td>${formatDuration(run)}</td><td><${Status} value=${run.status}/>${run.isDryRun ? html` <small>${t("dryRun")}</small>` : null}</td>
        </tr>`)}</tbody></table></div>` : html`<${EmptyState} message=${t("noRuns")}>
        ${!filtered ? html`<a class="button" href="#/projets">${t("projects")}</a>` : null}
      </${EmptyState}>`}
      <${Pager} page=${page} size=${pageSize} total=${list.data?.total ?? 0} onPage=${setPage}/>
    </${QueryState}>
  </section>`;
}

/**
 * Expose le bilan, les sets et l’arrêt manuel d’une exécution active.
 * @param {Object} props Identifiant du run, droits et rappel de notification.
 */
export function RunDetail({ id, admin, notify }) {
  const path = runApi(id);
  const query = useQuery(path);
  const run = query.data?.run;
  const action = useAction(notify);
  useRunProgress(id, run?.status === "running", query.refresh);
  return html`<section class="stack">
    <${PageHeader} section="runs" title=${t("runDetail")} parents=${runParent} description=${run ? date(run.startedAt) : null}>
      ${run ? html`<${Status} value=${run.status}/><a class="button" href=${runPage(id) + "/journal"}>${t("logs")}</a>` : null}
      ${admin && run?.status === "running" ? html`<button type="button" class="danger" disabled=${action.working}
        onClick=${() => action.act(async () => { await request(path + "/cancel", "POST"); query.refresh(); })}>${t("cancelRun")}</button>` : null}
    </${PageHeader}>
    <${QueryState} query=${query}>
      ${run ? html`<div class="panel stack">
        <div class="section-heading"><h2>${t("executionSummary")}</h2><div class="actions">
          <span class="muted">${formatDuration(run)}</span>
          ${run.isFull ? html`<span class="state">${t("full")}</span>` : null}
          ${run.isDryRun ? html`<span class="state">${t("dryRun")}</span>` : null}
        </div></div>
        <${Metrics} values=${setMetrics(query.data.sets ?? [])}/>
        ${run.status === "running" ? html`<progress aria-label=${t("running")}></progress>` : null}
        ${run.error ? html`<p class="error" role="alert">${run.error}</p>` : null}
      </div>` : null}
      <div class="table-wrap table-scroll"><table><thead><tr>
        <th scope="col">${t("sets")}</th><th scope="col">${t("state")}</th>
        ${countKeys.map((key) => html`<th class="cell-number" scope="col" key=${key}>${t(key)}</th>`)}
      </tr></thead><tbody>
        ${(query.data?.sets ?? []).map((set) => {
          const base = runPage(id) + "/sets/" + set.id;
          return html`<tr key=${set.id}>
            <th scope="row"><a href=${base}>${set.name}</a>${set.error ? html`<div class="error">${set.error}</div>` : null}</th>
            <td><${Status} value=${set.status}/></td>
            ${countKeys.map((key) => html`<td class="cell-number" key=${key}>${changeTypes.includes(key) && count(set.counters, key) > 0
              ? html`<a href=${base + "?type=" + key}>${displayCount(set.counters, key)}</a>`
              : displayCount(set.counters, key)}</td>`)}
          </tr>`;
        })}
      </tbody></table></div>
    </${QueryState}>
  </section>`;
}

/**
 * Consulte les mutations d’un set et exporte le résultat des filtres.
 * @param {Object} props Identifiants du run et du set, avec le filtre de type lu dans la route.
 */
export function ChangesPage({ id, setId, initialType }) {
  const detail = useQuery(runApi(id));
  const [page, setPage] = useState(1);
  const [type, setType] = useState(changeTypes.includes(initialType) ? initialType : "");
  const [search, setSearch] = useState("");
  const [searchedKey, setSearchedKey] = useState("");
  const endpoint = runApi(id) + `/sets/${safeId(setId)}/changes`;
  const filters = { type, q: searchedKey };
  const query = useQuery(endpoint + params({ ...filters, page, pageSize }));
  useEffect(() => {
    const delay = window.setTimeout(() => { setSearchedKey(search.trim()); setPage(1); }, 250);
    return () => window.clearTimeout(delay);
  }, [search]);
  const set = detail.data?.sets?.find((item) => item.id === setId);
  useRunProgress(id, detail.data?.run?.status === "running", query.refresh);
  return html`<section class="stack">
    <${PageHeader} section="runs" title=${set?.name ?? t("setChanges")} parents=${detailParent(id)} description=${set ? t("setChanges") : null}>
      ${query.data?.total ? html`<a class="button" href=${endpoint + ".csv" + params(filters)} download>${t("downloadCsv")}</a>` : null}
    </${PageHeader}>
    ${set ? html`<div class="panel"><${Metrics} values=${setMetrics([set]).filter(([label]) => label !== t("readers") && label !== t("unchanged"))}/></div>` : null}
    <div class="toolbar">
      <${Field} label=${t("type")} value=${type}
        onValue=${(value) => { setType(value); setPage(1); }}
        choice=${["", ...changeTypes].map((value) => [value, t(value || "all")])}/>
      <${Field} label=${t("rowKey")} type="search" value=${search} onValue=${setSearch}/>
    </div>
    <${QueryState} query=${query}>
      ${query.data?.total ? html`<div class="table-wrap table-scroll"><table>
        <thead><tr>${["rowKey", "type", "columns", "outcome"].map((key) => html`<th key=${key} scope="col">${t(key)}</th>`)}</tr></thead>
        <tbody>${query.data?.items.map((change, index) => html`<tr key=${change.rowKey + ":" + index}>
          <th scope="row">${change.rowKey}</th><td><${Status} value=${change.changeType}/></td>
          <td>${change.changedColumns?.join(", ") || "—"}</td>
          <td><details><summary>${[change.httpStatus, change.errorCode].filter(Boolean).join(" ") || "—"}</summary>
            ${change.errorMessage ? html`<p>${change.errorMessage}</p>` : null}
            <div>${t("attempts")} · ${number(change.attempts)}</div>
            ${change.before || change.after ? html`
              <div>${t("before")}</div><pre>${change.before ?? "—"}</pre>
              <div>${t("after")}</div><pre>${change.after ?? "—"}</pre>` : html`<small>${t("noValues")}</small>`}
          </details></td></tr>`)}</tbody></table></div>` : html`<${EmptyState} message=${t("noChanges")}/>`}
      <${Pager} page=${page} size=${pageSize} total=${query.data?.total ?? 0} onPage=${setPage}/>
    </${QueryState}>
  </section>`;
}

/**
 * Consulte et filtre le journal d’une exécution et suit les événements en direct.
 * @param {Object} props Identifiant du run et rappel de notification.
 */
export function LogsPage({ id, notify }) {
  const [page, setPage] = useState(1);
  const [setRunId, setSetRunId] = useState("");
  const [level, setLevel] = useState("");
  const [autoscroll, setAutoscroll] = useState(true);
  const log = useRef(null);
  const action = useAction(notify);
  const detail = useQuery(runApi(id));
  const list = useQuery(runApi(id) + "/logs" + params({ page, pageSize, setRunId, level }));
  const running = detail.data?.run?.status === "running";
  useRunProgress(id, running, list.refresh);
  useEffect(() => {
    if (running && autoscroll && log.current) log.current.scrollTop = log.current.scrollHeight;
  }, [list.data, autoscroll, running]);
  /**
   * Copie les messages visibles du journal sous forme de texte.
   */
  const copy = () => action.act(async () => {
    const text = (list.data?.items ?? []).map((entry) => `${date(entry.at)} · ${entry.level} · ${entry.message}`).join("\n");
    await navigator.clipboard.writeText(text);
    notify(t("done"));
  });
  return html`<section class="stack">
    <${PageHeader} section="runs" title=${t("logs")} parents=${detailParent(id)}>
      <button type="button" onClick=${copy} disabled=${action.working || !list.data?.items?.length}>${t("copy")}</button>
    </${PageHeader}>
    <div class="toolbar">
      <${Field} label=${t("sets")} value=${setRunId} onValue=${(id) => { setSetRunId(id); setPage(1); }}
        choice=${[["", t("all")], ...(detail.data?.sets ?? []).map((set) => [set.id, set.name])]}/>
      <${Field} label=${t("level")} value=${level} onValue=${(value) => { setLevel(value); setPage(1); }}
        choice=${[["", t("all")], ["debug", t("debug")], ["info", t("info")], ["warn", t("warning")], ["error", t("error")]]}/>
      ${running ? html`<${Field} label=${t("followLog")} type="checkbox" checked=${autoscroll} onValue=${setAutoscroll}/>` : null}
    </div>
    <${QueryState} query=${list}>
      ${list.data?.total ? html`<div class="table-wrap log" ref=${log}><table>
        <thead><tr>${["time", "level", "sets", "message"].map((key) => html`<th key=${key} scope="col">${t(key)}</th>`)}</tr></thead>
        <tbody>${list.data?.items.map((entry, index) => html`<tr key=${entry.at + index}>
          <th scope="row">${date(entry.at)}</th><td>${t(entry.level === "warn" ? "warning" : entry.level)}</td>
          <td>${detail.data?.sets.find((set) => set.id === entry.setRunId)?.name ?? "—"}</td><td>${entry.message}</td>
        </tr>`)}</tbody></table></div>` : html`<${EmptyState} message=${t("noLogs")}/>`}
      <${Pager} page=${page} size=${pageSize} total=${list.data?.total ?? 0} onPage=${setPage}/>
    </${QueryState}>
  </section>`;
}
