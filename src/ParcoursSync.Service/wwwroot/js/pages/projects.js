// Liste des projets, édition et validation de la configuration.
import { params, request, saveJson } from "../api.js";
import { t } from "../i18n/fr.js";
import { date, Dialog, EmptyState, Field, html, navigate, PageHeader, QueryState, safeId, Status, Tabs, useAction, useEffect, useId, useQuery, useRef, useState } from "../ui.js";
import { PREVIEW_LIMITS, PreviewTab, SetPreview } from "./preview.js";

/**
 * Prépare les valeurs initiales d’un projet à créer.
 */
const emptyProject = () => ({
  version: 1, name: "", enabled: true, schedule: null,
  source: { connectionString: "", commandTimeoutSeconds: 300 },
  target: { baseUrl: "", apiKey: "", requestsPerMinute: 500 }, sets: [],
});

/**
 * Crée un brouillon de set avec un identifiant et les règles de synchronisation par défaut.
 */
const emptySet = () => ({
  id: crypto.randomUUID(), name: "", enabled: true, sql: "", mode: "row",
  request: { method: "PUT", path: "", bodyExclude: [], nullHandling: "omit", idInBody: false },
  batch: null, onMissing: "ignore", deleteRequest: null, stopOnError: true, storeValues: false,
});

/**
 * Construit le chemin HTTP d’un projet enregistré.
 * @param {string} id Identifiant du projet.
 * @returns {string} Chemin relatif de l’API.
 */
const projectPath = (id) => `/api/projects/${safeId(id)}`;
/**
 * Construit la route interne de l’éditeur d’un projet.
 * @param {string} id Identifiant du projet ou route de création.
 * @returns {string} Route interne.
 */
const editPath = (id) => `/projets/${safeId(id)}`;
/**
 * Construit le lien direct vers l’onglet de configuration des sets.
 * @param {string} id Identifiant du projet.
 * @returns {string} Route avec onglet sélectionné.
 */
const setsPath = (id) => editPath(id) + "?tab=sets";
/**
 * Construit la route de l’onglet Aperçu avec le set et la limite choisis.
 * @param {string} id Identifiant du projet.
 * @param {string} setId Identifiant du set à lire.
 * @param {number} [limit] Nombre de lignes à lire, 0 pour toutes.
 * @returns {string} Route interne.
 */
const previewPath = (id, setId, limit) =>
  editPath(id) + "?tab=preview&set=" + safeId(setId) + (limit === undefined ? "" : "&limit=" + limit);
/**
 * Lien parent utilisé par les écrans d’édition de projet et de set.
 */
const projectParent = [[t("projects"), "#/projets"]];
/**
 * Ordre des sections du projet utilisé par la navigation clavier.
 */
const projectTabs = ["general", "source", "target", "sets", "preview"];

/**
 * Permet de remplacer un secret enregistré sans le révéler dans le formulaire.
 * @param {Object} props Libellé, valeur de référence et rappel de remplacement.
 */
function SecretField({ label, value, onValue }) {
  const [replacing, setReplacing] = useState(!value);
  if (replacing) return html`<${Field} label=${label} type="password" value=${value === "••••" ? "" : value}
    autoComplete="new-password" onValue=${onValue}/>`;
  return html`<div class="field">
    <span class="field-label">${label}</span>
    <div class="actions"><span aria-label=${t("secretConfigured")}>••••</span>
      <button type="button" class="quiet" onClick=${() => setReplacing(true)}>${t("replace")}</button>
    </div>
  </div>`;
}

/**
 * Présente les projets et leurs actions d’import, d’exécution et de gestion.
 * @param {Object} props Droits de l’utilisateur et rappel de notification.
 */
export function ProjectsPage({ admin, notify }) {
  const list = useQuery("/api/projects");
  const action = useAction(notify);
  const upload = useRef(null);
  const [dialog, setDialog] = useState(null);
  const [typed, setTyped] = useState("");
  const [full, setFull] = useState(false);
  const [dryRun, setDryRun] = useState(false);
  const running = list.data?.some((project) => project.lastRun?.status === "running");
  useEffect(() => {
    if (!running) return;
    const poll = window.setInterval(list.refresh, 2500);
    return () => window.clearInterval(poll);
  }, [running, list.refresh]);

  /**
   * Réinitialise les options en ouvrant un dialogue pour le projet désigné.
   */
  const open = (mode, project) => { setDialog({ mode, project }); setTyped(""); setFull(false); setDryRun(false); };

  /**
   * Soumet l’action confirmée pour le projet et actualise la liste.
   */
  const perform = () => action.act(async () => {
    const { mode, project } = dialog;
    const path = projectPath(project.id);
    if (mode === "runNow") {
      const run = await request(path + "/run", "POST", { full, dryRun });
      navigate(`/executions/${run.id}`);
    } else if (mode === "delete") {
      await request(path, "DELETE");
    } else {
      await request(path + "/duplicate", "POST", { name: typed || undefined });
    }
    setDialog(null);
    list.refresh();
    notify(t("done"));
  });
  /**
   * Lit un fichier choisi et ouvre la définition après import réussi.
   */
  const importFile = (event) => {
    const file = event.target.files?.[0];
    event.target.value = "";
    if (!file) return;
    action.act(async () => {
      const project = await request("/api/projects/import", "POST", JSON.parse(await file.text()));
      list.refresh();
      navigate(editPath(project.id));
    });
  };

  const headings = ["name", "schedule", "lastRun", "nextRun", "state", "actions"];
  return html`<section>
    <${PageHeader} section="projects" title=${t("projects")}>
      ${admin ? html`<button type="button" onClick=${() => upload.current.click()}>${t("import")}</button>
        <input type="file" accept=".json,application/json" ref=${upload} hidden onChange=${importFile}/>` : null}
    </${PageHeader}>
    ${admin && list.data?.length ? html`<div class="toolbar row-toolbar">
      <a class="button primary push-end" href="#/projets/nouveau">${t("newProject")}</a>
    </div>` : null}
    <${QueryState} query=${list} empty=${t("emptyProjects")} emptyActions=${admin ?
      html`<a class="button primary" href="#/projets/nouveau">${t("newProject")}</a>` : null}>
      <div class="table-wrap table-scroll">
        <table>
          <thead><tr>${headings.map((key) => html`<th key=${key} scope="col">${t(key)}</th>`)}</tr></thead>
          <tbody>${list.data?.map((project) => html`<tr key=${project.id}>
            <th scope="row"><a href=${"#" + editPath(project.id)}>${project.name}</a></th>
            <td>${project.cron ? html`<code>${project.cron}</code> <small>${project.timeZone}</small>` : t("manual")}</td>
            <td><${Status} value=${project.lastRun?.status}/> ${project.lastRun ?
              html`<a class="cell-detail" href=${`#/executions/${project.lastRun.id}`}>${date(project.lastRun.startedAt)}</a>` : null}</td>
            <td>${date(project.nextRun)}</td>
            <td><span class=${project.enabled ? "state state--succeeded" : "state"}>${t(project.enabled ? "enabled" : "disabled")}</span></td>
            <td><div class="actions row-actions">
              ${project.lastRun?.status === "running" ? html`<a class="button" href=${`#/executions/${project.lastRun.id}`}>${t("follow")}</a>`
                : admin ? html`<button type="button" onClick=${() => open("runNow", project)}>${t("runNow")}</button>` : null}
              ${admin ? html`<details class="row-menu">
                <summary>${t("projectActions")}</summary>
                <div class="actions">
                  <button type="button" class="quiet" onClick=${() => open("duplicate", project)}>${t("duplicate")}</button>
                  <button type="button" class="quiet" onClick=${() => action.act(async () =>
                    saveJson(project.name + ".json", await request(projectPath(project.id) + "/export")))}>${t("export")}</button>
                  <button type="button" class="danger" onClick=${() => open("delete", project)}>${t("delete")}</button>
                </div>
              </details>` : null}
            </div></td>
          </tr>`)}</tbody>
        </table>
      </div>
    </${QueryState}>
    ${dialog ? html`<${Dialog} title=${t(dialog.mode === "delete" ? "confirmDelete" : dialog.mode)}
      onClose=${() => setDialog(null)} onSubmit=${perform} error=${action.failure?.message}
      submit=${t(dialog.mode === "runNow" ? "start" : dialog.mode)}
      disabled=${action.working || (dialog.mode === "delete" && typed !== dialog.project.name)}>
      <p class="muted">${dialog.project.name}</p>
      ${dialog.mode === "runNow" ? html`<div class="checks">
        <${Field} label=${t("full")} type="checkbox" checked=${full} onValue=${setFull}/>
        <${Field} label=${t("dryRun")} type="checkbox" checked=${dryRun} onValue=${setDryRun}/>
      </div>` : html`<${Field} label=${t("name")} value=${typed} onValue=${setTyped}
        hint=${dialog.mode === "delete" ? t("typeName") : undefined}/>`}
    </${Dialog}>` : null}
  </section>`;
}

/**
 * Charge la définition ou conserve son brouillon partagé entre l’éditeur et ses sets.
 * @param {string} id Identifiant du projet ou route de création.
 * @param {Object
 * null} draft Brouillon courant du routeur.
 * @param {Function} setDraft Rappel qui remplace le brouillon partagé.
 * @returns {Object} Définition, état de chargement et rappel de modification.
 */
function useProject(id, draft, setDraft) {
  const query = useQuery(draft?.id === id || id === "nouveau" ? null : projectPath(id));
  const project = draft?.id === id ? draft.project : null;
  useEffect(() => {
    if (project) return;
    const current = id === "nouveau" ? emptyProject() : query.data;
    if (current) setDraft({ id, project: current, dirty: false });
  }, [id, project, query.data, setDraft]);
  /**
   * Marque la définition modifiée pour déclencher la protection des brouillons.
   */
  const saveDraft = (next) => setDraft({ id, project: next, dirty: true });
  return { project, query, saveDraft };
}

/**
 * Édite la définition dans plusieurs onglets et n’écrit au magasin que lors de l’enregistrement.
 * @param {Object} props Identifiant, droits, brouillon partagé et onglet lu dans la route.
 */
export function ProjectEditor({ id, admin, draft, setDraft, notify, activeTab, routeQuery }) {
  const { project, query, saveDraft } = useProject(id, draft, setDraft);
  const panelId = useId();
  // L’aperçu lit la source : il est réservé aux administrateurs, comme son API.
  const tabs = admin ? projectTabs : projectTabs.filter((item) => item !== "preview");
  const tab = tabs.includes(activeTab) ? activeTab : "general";
  const previewLimit = Number(routeQuery?.get("limit"));
  /**
   * Met à jour l’onglet dans la route sans ajouter une entrée à l’historique.
   */
  const selectTab = (next) => navigate(editPath(id) + (next === "general" ? "" : "?tab=" + next), true);
  const [connections, setConnections] = useState(null);
  const [cronPreview, setCronPreview] = useState(null);
  const action = useAction(notify);
  if (!project) return html`<${QueryState} query=${query}/>`;
  const patch = (fields) => saveDraft({ ...project, ...fields });
  /**
   * Ouvre un set neuf dont l’annulation ne crée aucune entrée.
   */
  const add = () => navigate(editPath(id) + "/sets/nouveau");
  /**
   * Déplace un set dans le brouillon en préservant son identifiant.
   */
  const move = (index, offset) => {
    const sets = project.sets.slice();
    [sets[index], sets[index + offset]] = [sets[index + offset], sets[index]];
    patch({ sets });
  };
  /**
   * Soumet le projet et conserve l’onglet sélectionné après l’enregistrement.
   */
  const save = (event) => {
    event.preventDefault();
    if (!admin) return;
    action.act(async () => {
      const data = {
        ...project,
        source: { ...project.source, connectionString: project.source.connectionString ?? "" },
        target: { ...project.target, apiKey: project.target.apiKey ?? "" },
      };
      const saved = await request(id === "nouveau" ? "/api/projects" : projectPath(id), id === "nouveau" ? "POST" : "PUT", data);
      setDraft({ id: saved.id, project: saved, dirty: false });
      navigate(editPath(saved.id) + (tab === "general" ? "" : "?tab=" + tab));
      notify(t("done"));
    });
  };
  /**
   * Teste les deux connexions à partir des valeurs du brouillon affiché.
   */
  const check = () => action.act(async () => {
    setConnections(await request("/api/projects/test-connections", "POST", project));
  });
  /**
   * Applique les nouvelles valeurs d’horaire et invalide son ancien aperçu.
   */
  const updateSchedule = (fields) => {
    setCronPreview(null);
    patch({ schedule: { cron: null, timeZone: "UTC", ...project.schedule, ...fields } });
  };
  const connection = connections?.find((result) => result.target === (tab === "source" ? "source" : "parcours"));

  return html`<form onSubmit=${save} class="stack">
    <${PageHeader} section="projects" title=${project.name || t("newProject")} parents=${projectParent}>
      ${draft.dirty ? html`<span class="edit-status" role="status">${t("draftChanged")}</span>` : null}
      <button type="button" class="quiet" onClick=${() => navigate("/projets")}>${t("cancel")}</button>
      ${admin ? html`<button class="primary" type="submit" disabled=${action.working || !draft.dirty}>${t("save")}</button>` : null}
    </${PageHeader}>
    <${Tabs} items=${tabs} value=${tab} onChange=${selectTab} label=${t("project")} panelId=${panelId}/>
    ${action.failure ? html`<div class="error" role="alert">${action.failure.message}
      ${action.failure.findings?.map((finding) => html`<div key=${finding.path + finding.code}>${finding.path} · ${finding.message}</div>`)}
    </div>` : null}
    <fieldset class="panel stack" disabled=${!admin} role="tabpanel" id=${panelId}
      aria-labelledby=${panelId + "-" + tab}>
      ${tab === "general" ? html`
        <h2>${t("projectSettings")}</h2>
        <div class="grid-fields two-columns">
          <${Field} label=${t("name")} required value=${project.name} onValue=${(name) => patch({ name })}/>
          <${Field} label=${t("automationEnabled")} type="checkbox" checked=${project.enabled} onValue=${(enabled) => patch({ enabled })}/>
          <${Field} label=${t("schedule")} value=${project.schedule?.cron} hint=${t("cronHint")}
            onValue=${(cron) => updateSchedule({ cron: cron || null })}/>
          <${Field} label=${t("timeZone")} value=${project.schedule?.timeZone ?? "UTC"}
            onValue=${(timeZone) => updateSchedule({ timeZone })}/>
        </div>
        ${project.schedule?.cron ? html`<div class="actions">
          <button type="button" disabled=${action.working} onClick=${() => action.act(async () => {
            const preview = await request("/api/schedule" + params(project.schedule));
            setCronPreview(preview.next);
          })}>${t("nextTimes")}</button>
          ${cronPreview ? html`<span aria-live="polite">${cronPreview.map(date).join(" · ") || t("noScheduledTimes")}</span>` : null}
        </div>` : html`<p class="muted">${t("cronEmpty")}</p>`}` : null}
      ${tab === "source" ? html`
        <div class="grid-fields">
          <${SecretField} label=${t("connection")} value=${project.source.connectionString}
            onValue=${(connectionString) => patch({ source: { ...project.source, connectionString } })}/>
          <${Field} label=${t("timeout")} type="number" numberValue value=${project.source.commandTimeoutSeconds}
            onValue=${(commandTimeoutSeconds) => patch({ source: { ...project.source, commandTimeoutSeconds } })}/>
        </div>` : null}
      ${tab === "target" ? html`<div class="grid-fields">
        <${Field} label=${t("baseUrl")} type="url" value=${project.target.baseUrl}
          onValue=${(baseUrl) => patch({ target: { ...project.target, baseUrl } })}/>
        <${SecretField} label=${t("key")} value=${project.target.apiKey}
          onValue=${(apiKey) => patch({ target: { ...project.target, apiKey } })}/>
        <${Field} label=${t("requests")} type="number" numberValue value=${project.target.requestsPerMinute}
          onValue=${(requestsPerMinute) => patch({ target: { ...project.target, requestsPerMinute } })}/>
      </div>` : null}
      ${tab === "source" || tab === "target" ? html`
        <div class="actions">
          <button type="button" disabled=${action.working} onClick=${check}>${t("test")}</button>
          <div aria-live="polite">${connection ? html`<span class=${connection.succeeded ? "state state--succeeded" : "state state--failed"}>
            ${connection.succeeded ? t("connected") + " · " + Math.round(connection.milliseconds) + " ms" : connection.message || t("connectionFailed")}
          </span>` : null}</div>
        </div>` : null}
      ${tab === "sets" ? html`
        <div class="section-heading"><h2>${t("sets")}</h2>
          ${admin ? html`<button type="button" class="primary" onClick=${add}>${t("addSet")}</button>` : null}
        </div>
        ${project.sets.length ? html`<div class="table-wrap table-scroll"><table>
          <thead><tr>${["rowOrder", "name", "path", "mode", "onError", "onMissing", "actions"].map((key) =>
            html`<th key=${key} scope="col">${t(key)}</th>`)}</tr></thead>
          <tbody>${project.sets.map((set, index) => html`<tr key=${set.id}
            draggable=${admin} onDragStart=${(event) => event.dataTransfer.setData("text/plain", String(index))}
            onDragOver=${(event) => event.preventDefault()}
            onDrop=${(event) => {
              event.preventDefault();
              const raw = event.dataTransfer.getData("text/plain");
              const start = Number(raw);
              if (!raw || !Number.isInteger(start) || start < 0 || start >= project.sets.length || start === index) return;
              const sets = project.sets.slice();
              sets.splice(index, 0, sets.splice(start, 1)[0]);
              patch({ sets });
            }}>
            <td class="cell-number">${index + 1}</td>
            <th scope="row"><a href=${"#" + editPath(id) + "/sets/" + set.id}>${set.name || t("edit")}</a>
              ${!set.enabled ? html`<small class="cell-detail">${t("inactiveSet")}</small>` : null}</th>
            <td><code>${set.request.method} ${set.request.path}</code></td><td>${t(set.mode)}</td>
            <td>${t(set.stopOnError ? "stop" : "continue")}</td><td>${t(set.onMissing)}</td>
            <td>${admin ? html`<div class="actions">
              <a class="button quiet" href=${"#" + previewPath(id, set.id)}>${t("previewShort")}</a>
              <button type="button" class="icon-button quiet" disabled=${index === 0} aria-label=${t("up")} onClick=${() => move(index, -1)}>↑</button>
              <button type="button" class="icon-button quiet" disabled=${index === project.sets.length - 1} aria-label=${t("down")} onClick=${() => move(index, 1)}>↓</button>
              <button type="button" class="quiet danger" onClick=${() => patch({ sets: project.sets.filter((item) => item.id !== set.id) })}>${t("delete")}</button>
            </div>` : null}</td>
          </tr>`)}</tbody>
        </table></div>` : html`<${EmptyState} message=${t("noSets")}/>`}` : null}
      ${tab === "preview" ? html`<${PreviewTab} project=${project} setId=${routeQuery?.get("set")}
        limit=${PREVIEW_LIMITS.includes(previewLimit) && routeQuery?.has("limit") ? previewLimit : 25}
        onChange=${(setId, limit) => navigate(previewPath(id, setId, limit), true)}
        setsHref=${"#" + setsPath(id)} setHref=${(setId) => "#" + editPath(id) + "/sets/" + safeId(setId)}/>` : null}
    </fieldset>
  </form>`;
}

/**
 * Prévisualise un set et applique ses modifications au brouillon du projet.
 * @param {Object} props Identifiants du projet et du set, droits et référence à l’état de modification locale.
 */
export function SetEditor({ id, setId, admin, draft, setDraft, notify, dirtyRef }) {
  const { project, query, saveDraft } = useProject(id, draft, setDraft);
  const [newSet] = useState(() => setId === "nouveau" ? emptySet() : null);
  const original = newSet ?? project?.sets.find((item) => item.id === setId);
  const [value, setValue] = useState(null);
  useEffect(() => { if (original) setValue(original); }, [original]);
  if (!project) return html`<${QueryState} query=${query}/>`;
  if (!original || !value) return html`<p>${t("missing")}</p>`;

  const patch = (fields) => {
    dirtyRef.current = true;
    setValue((previous) => ({ ...previous, ...fields }));
  };
  /**
   * Revient à la liste des sets du même projet.
   */
  const returnToSets = () => navigate(setsPath(id));
  /**
   * Fusionne les modifications du gabarit avec les paramètres existants.
   */
  const setRequest = (fields) => patch({ request: { ...value.request, ...fields } });
  const configuredSet = { ...value, request: { ...value.request, jsonColumns: (value.request.jsonColumns ?? []).filter(Boolean) } };
  return html`<form class="stack" onSubmit=${(event) => {
    event.preventDefault();
    if (!admin) return;
    dirtyRef.current = false;
    const sets = newSet ? [...project.sets, configuredSet]
      : project.sets.map((item) => item.id === setId ? configuredSet : item);
    saveDraft({ ...project, sets });
    returnToSets();
  }}>
    <${PageHeader} section="projects" title=${value.name || t("addSet")}
      parents=${[...projectParent, [project.name || t("newProject"), "#" + setsPath(id)]]} description=${admin ? t("applySetHint") : null}>
      <button type="button" onClick=${returnToSets}>${t("cancel")}</button>
      ${admin ? html`<button type="submit" class="primary" disabled=${value === original}>${t("applySet")}</button>` : null}
    </${PageHeader}>
    <fieldset class="panel stack" disabled=${!admin}>
      <h2>${t("source")}</h2>
      <${Field} label=${t("name")} required value=${value.name} onValue=${(name) => patch({ name })}/>
      <${Field} label=${t("sql")} hint=${t("rowKeyHint")} textarea className="code" value=${value.sql}
        onValue=${(sql) => patch({ sql })}/>
      <${SetPreview} project=${project} set=${configuredSet} resetKey=${value}/>
    </fieldset>
    <fieldset class="panel grid-fields two-columns" disabled=${!admin}>
      <h2 class="span-all">${t("setRequest")}</h2>
      <${Field} label=${t("method")} value=${value.request.method} choice=${["PUT", "POST", "PATCH", "DELETE"].map((method) => [method, method])}
        onValue=${(method) => setRequest({ method })}/>
      <${Field} label=${t("path")} value=${value.request.path} onValue=${(path) => setRequest({ path })}/>
      <${Field} label=${t("exclude")} value=${value.request.bodyExclude.join(",")}
        onValue=${(text) => setRequest({ bodyExclude: text.split(",").map((part) => part.trim()) })}/>
      <${Field} label=${t("jsonColumns")} value=${(value.request.jsonColumns ?? []).join(",")}
        onValue=${(text) => setRequest({ jsonColumns: text.split(",").map((part) => part.trim()) })}/>
      <${Field} label=${t("nulls")} value=${value.request.nullHandling} choice=${[["omit", t("omit")], ["null", t("sendNull")]]}
        onValue=${(nullHandling) => setRequest({ nullHandling })}/>
      <${Field} label=${t("idInBody")} type="checkbox" checked=${value.request.idInBody} onValue=${(idInBody) => setRequest({ idInBody })}/>
      <${Field} label=${t("mode")} value=${value.mode} choice=${["row", "batch"].map((mode) => [mode, t(mode)])}
        onValue=${(mode) => patch(mode === "batch" ? { mode, batch: { size: 500, itemsProperty: "items" }, onMissing: "ignore", deleteRequest: null }
          : { mode, batch: null })}/>
      ${value.mode === "batch" ? html`
        <${Field} label=${t("batchSize")} type="number" numberValue value=${value.batch?.size ?? 500}
          onValue=${(size) => patch({ batch: { itemsProperty: "items", ...value.batch, size } })}/>
        <${Field} label=${t("batchProperty")} value=${value.batch?.itemsProperty ?? "items"}
          onValue=${(itemsProperty) => patch({ batch: { size: 500, ...value.batch, itemsProperty } })}/>` : null}
    </fieldset>
    <fieldset class="panel grid-fields two-columns" disabled=${!admin}>
      <h2 class="span-all">${t("setBehavior")}</h2>
      <${Field} label=${t("enabled")} type="checkbox" checked=${value.enabled} onValue=${(enabled) => patch({ enabled })}/>
      <${Field} label=${t("onError")} value=${String(value.stopOnError)} choice=${[["true", t("stop")], ["false", t("continue")]]}
        onValue=${(behavior) => patch({ stopOnError: behavior === "true" })}/>
      ${value.mode === "row" ? html`<${Field} label=${t("onMissing")} value=${value.onMissing}
        choice=${[["ignore", t("ignore")], ["delete", t("delete")]]}
        onValue=${(onMissing) => patch({ onMissing, deleteRequest: onMissing === "delete" ? { method: "DELETE", path: "" } : null })}/>` : null}
      ${value.onMissing === "delete" ? html`<${Field} label=${t("deleteRequest")} value=${value.deleteRequest?.path}
        onValue=${(path) => patch({ deleteRequest: { method: "DELETE", path } })}/>` : null}
      <${Field} label=${t("storeValues")} type="checkbox" checked=${value.storeValues} hint=${t("personal")}
        onValue=${(storeValues) => patch({ storeValues })}/>
    </fieldset>
  </form>`;
}
