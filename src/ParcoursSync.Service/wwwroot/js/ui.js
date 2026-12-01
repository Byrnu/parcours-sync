// Composants d'interface et hooks partagés.
import { request } from "./api.js";
import { t } from "./i18n/fr.js";

export const { useState, useEffect, useRef, useId, useCallback, useMemo } = React;
/**
 * Gabarit htm lié à React pour construire des éléments sans transformation JSX.
 */
export const html = htm.bind(React.createElement);
/**
 * Change la route du hash et peut remplacer l’entrée quand seule la présentation change.
 * @param {string} route Route interne sans le caractère dièse.
 * @param {boolean} [replace=false] Remplace l’entrée courante plutôt que d’en ajouter une.
 */
export const navigate = (route, replace = false) => {
  if (!replace) {
    window.location.hash = "#" + route;
    return;
  }
  window.history.replaceState(null, "", "#" + route);
  window.dispatchEvent(new HashChangeEvent("hashchange"));
};

/**
 * Pictogrammes communs à la navigation principale et aux en-têtes.
 */
export const navIcons = { projects: "▤", runs: "↻", settings: "⚙", help: "?" };
/**
 * Formate un instant dans le fuseau du navigateur, avec un tiret si absent.
 * @param {string} [value] Horodatage transmis par l’API.
 * @returns {string} Date et heure courtes.
 */
export const date = (value) => value ? new Intl.DateTimeFormat("fr-CA", {
  dateStyle: "medium", timeStyle: "short",
}).format(new Date(value)) : "—";
/**
 * Formate les compteurs avec les conventions françaises canadiennes.
 * @param {number} [value] Compteur brut.
 * @returns {string} Compteur formaté.
 */
export const number = (value) => new Intl.NumberFormat("fr-CA").format(value ?? 0);
/**
 * Encode un identifiant à insérer dans un segment de route.
 * @param {string} value Identifiant interne.
 * @returns {string} Segment encodé.
 */
export const safeId = (value) => encodeURIComponent(value);
/**
 * Ordre partagé des compteurs de progression et de bilan.
 */
export const countKeys = ["readers", "new", "changed", "unchanged", "removed", "failed"];
/**
 * Symboles qui rendent chaque état distinct sans dépendre de sa couleur.
 */
const stateSigns = { succeeded: "✓", partial: "◐", failed: "✖", skipped: "⏭", cancelled: "⊘", running: "▶", pending: "○",
  new: "+", changed: "~", removed: "−", unchanged: "=" };

/**
 * Charge une ressource JSON et annule la requête si le composant change de ressource.
 * @param {string
 * null} url Chemin de lecture ou valeur nulle pour désactiver la lecture.
 * @returns {Object} Données, erreur, chargement et rappel de rafraîchissement.
 */
export function useQuery(url) {
  const [revision, setRevision] = useState(0);
  const [state, setState] = useState({ url, data: null, error: null, loading: Boolean(url) });
  const refresh = useCallback(() => setRevision((value) => value + 1), []);
  useEffect(() => {
    if (!url) {
      setState({ url: null, data: null, error: null, loading: false });
      return;
    }
    const cancellation = new AbortController();
    setState((previous) => ({ url, data: previous.url === url ? previous.data : null, error: null, loading: true }));
    request(url, "GET", undefined, cancellation.signal).then((data) => {
      if (!cancellation.signal.aborted) setState({ url, data, error: null, loading: false });
    }).catch((error) => {
      if (!cancellation.signal.aborted) setState({ url, data: null, error: error.message, loading: false });
    });
    return () => cancellation.abort();
  }, [url, revision]);
  return state.url === url ? { ...state, refresh } : { data: null, error: null, loading: Boolean(url), refresh };
}

/**
 * Actualise un run par événements SSE, avec interrogation périodique si le flux est coupé.
 * @param {string} id Identifiant du run suivi.
 * @param {boolean} active Indique que le run est en cours.
 * @param {Function} refresh Rappel de relecture des données.
 */
export function useRunProgress(id, active, refresh) {
  useEffect(() => {
    if (!active) return;
    let poll;
    let update;
    const stream = new EventSource(`/api/runs/${safeId(id)}/stream`);
    /**
     * Regroupe les événements reçus en rafale en une seule relecture de la ressource.
     */
    const debounce = () => {
      clearTimeout(update);
      update = setTimeout(refresh, 170);
    };
    ["set-started", "set-progress", "set-completed", "log"].forEach((name) => stream.addEventListener(name, debounce));
    stream.addEventListener("run-completed", () => { stream.close(); refresh(); });
    stream.onerror = () => {
      stream.close();
      if (!poll) poll = setInterval(refresh, 3000);
    };
    return () => {
      stream.close();
      clearInterval(poll);
      clearTimeout(update);
    };
  }, [active, id, refresh]);
}

/**
 * Suit l’exécution et l’échec d’une action utilisateur.
 * @param {Function} [notify] Rappel de notification du message publiable.
 * @returns {Object} Opération encadrée et état associé.
 */
export function useAction(notify) {
  const [working, setWorking] = useState(false);
  const [failure, setFailure] = useState(null);
  /**
   * Exécute une opération asynchrone et expose son résultat ou son échec.
   * @param {Function} operation Opération déclenchée par l’utilisateur.
   */
  const act = async (operation) => {
    setWorking(true);
    setFailure(null);
    try {
      return await operation();
    } catch (error) {
      setFailure(error);
      notify?.(error.message);
      return undefined;
    } finally {
      setWorking(false);
    }
  };
  return { act, working, failure };
}

/**
 * Affiche une puce dont le libellé et le symbole identifient l’état.
 * @param {Object} props Propriétés de la puce.
 * @param {string} [props.value] Identifiant d’état, si une exécution existe.
 */
export function Status({ value }) {
  if (!value) return html`<span class="muted">${t("never")}</span>`;
  return html`<span class=${`state state--${value}`}><span aria-hidden="true">${stateSigns[value] ?? "•"}</span> ${t(value)}</span>`;
}

/**
 * Réunit le fil d’Ariane, l’identité de l’écran et ses actions disponibles.
 * @param {Object} props Propriétés du bandeau.
 * @param {string} props.section Entrée de navigation représentée par le bandeau.
 * @param {string} props.title Titre principal de l’écran.
 * @param {Array} [props.parents] Liens parents, de la racine à l’écran précédent.
 * @param {string} [props.description] Contexte complémentaire du titre.
 * @param {*} [props.children] Actions et états associés au bandeau.
 */
export function PageHeader({ section, title, parents = [], description, children }) {
  const links = [[t("app"), "#/projets"], ...parents];
  return html`<header class="page-header">
    <nav class="breadcrumbs" aria-label=${t("breadcrumbs")}>
      ${links.map(([label, href]) => html`<${React.Fragment} key=${href}>
        <a href=${href}>${label}</a><span aria-hidden="true">›</span>
      </${React.Fragment}>`)}
      <span aria-current="page">${title}</span>
    </nav>
    <div class="page-band">
      <div class="page-heading">
        <span class="nav-icon" aria-hidden="true">${navIcons[section]}</span>
        <div><h1 tabIndex="-1">${title}</h1>${description ? html`<p class="page-description">${description}</p>` : null}</div>
      </div>
      ${children ? html`<div class="actions">${children}</div>` : null}
    </div>
  </header>`;
}

/**
 * Affiche un message d’absence de données et une action éventuelle.
 */
export function EmptyState({ message, children }) {
  return html`<div class="empty"><p>${message}</p>${children ? html`<div class="actions">${children}</div>` : null}</div>`;
}

/**
 * Affiche les valeurs d’un bilan sous forme d’associations libellé-valeur.
 * @param {Object} props Propriétés du bilan.
 * @param {Array} props.values Paires composées d’un libellé et de sa valeur.
 */
export function Metrics({ values }) {
  return html`<dl class="metrics">${values.map(([label, value]) => html`
    <div key=${label}><dt>${label}</dt><dd>${value}</dd></div>`)}</dl>`;
}

/**
 * Affiche les onglets, leur panneau actif et la navigation clavier.
 * @param {Object} props Propriétés de la barre d’onglets.
 * @param {string[]} props.items Clés de libellés dans l’ordre de navigation.
 * @param {string} props.value Clé de l’onglet actif.
 * @param {Function} props.onChange Rappel de sélection.
 * @param {string} props.label Nom accessible de la barre.
 * @param {string} props.panelId Identifiant du panneau associé.
 */
export function Tabs({ items, value, onChange, label, panelId }) {
  /**
   * Déplace le focus et la sélection selon les touches de navigation d’un groupe d’onglets.
   * @param {KeyboardEvent} event Action clavier.
   * @param {number} index Position de départ.
   */
  const handleKey = (event, index) => {
    const last = items.length - 1;
    const target = { ArrowLeft: (index + last) % items.length, ArrowRight: (index + 1) % items.length, Home: 0, End: last }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    const key = items[target];
    onChange(key);
    document.getElementById(panelId + "-" + key)?.focus();
  };
  return html`<div class="tabs" role="tablist" aria-label=${label}>${items.map((key, index) => html`
    <button key=${key} id=${panelId + "-" + key} role="tab" aria-controls=${panelId} aria-selected=${value === key}
      tabIndex=${value === key ? 0 : -1} type="button" onKeyDown=${(event) => handleKey(event, index)}
      onClick=${() => onChange(key)}>${t(key)}</button>`)}</div>`;
}

/**
 * Affiche les états de chargement, d’erreur et d’absence de résultats autour du contenu.
 */
export function QueryState({ query, children, empty = t("noContent"), emptyActions }) {
  if (query.error) return html`<p class="error" role="alert">${query.error} <button type="button" onClick=${query.refresh}>${t("retry")}</button></p>`;
  if (query.loading && !query.data) return html`<div class="loading" aria-busy="true">${t("loading")}</div>`;
  if (query.data === null || (Array.isArray(query.data) && !query.data.length)) return html`<${EmptyState} message=${empty}>${emptyActions}</${EmptyState}>`;
  return children;
}

/**
 * Associe un contrôle de saisie à son libellé, son aide et son message de validation.
 * @param {Object} props Propriétés du contrôle, dont le type, la valeur et le rappel de changement.
 */
export function Field({ label, hint, error, value, checked, onValue, numberValue, type = "text", choice, className, required, textarea, min, max, autoComplete }) {
  const id = useId();
  const common = {
    id, required, min, max, autoComplete, "aria-describedby": hint || error ? id + "-note" : undefined,
    "aria-invalid": error ? "true" : undefined,
    onChange: (event) => onValue(type === "checkbox" ? event.target.checked :
      numberValue ? (event.target.value === "" ? "" : Number(event.target.value)) : event.target.value),
  };
  return html`<div class=${type === "checkbox" ? "field field--check" : "field"}>
    <label htmlFor=${id}>${label}</label>
    ${choice ? html`<select ...${common} value=${value ?? ""}>${choice.map(([code, title]) =>
      html`<option key=${code} value=${code}>${title}</option>`)}</select>`
      : textarea ? html`<textarea ...${common} class=${className} value=${value ?? ""}></textarea>`
      : html`<input ...${common} type=${type} value=${type === "checkbox" ? undefined : value ?? ""} checked=${checked}/>`}
    ${error || hint ? html`<small id=${id + "-note"} class=${error ? "field-error" : ""}>${error ?? hint}</small>` : null}
  </div>`;
}

/**
 * Affiche l’intervalle de résultats et borne les actions de changement de page.
 * @param {Object} props Paramètres de pagination et rappel de sélection.
 */
export function Pager({ page, size, total, onPage }) {
  if (!total) return null;
  return html`<nav class="pager" aria-label=${t("pagination")}>
    <span class="count">${number((page - 1) * size + 1)}–${number(Math.min(page * size, total))} / ${number(total)}</span>
    <button type="button" disabled=${page <= 1} onClick=${() => onPage(page - 1)}>${t("previous")}</button>
    <span aria-current="page">${number(page)} / ${number(Math.ceil(total / size))}</span>
    <button type="button" disabled=${page * size >= total} onClick=${() => onPage(page + 1)}>${t("next")}</button>
  </nav>`;
}

/**
 * Ouvre un dialogue modal natif et transmet la soumission après validation du formulaire.
 * @param {Object} props Propriétés du dialogue et rappels de soumission et de fermeture.
 */
export function Dialog({ title, onClose, onSubmit, submit, disabled, error, children }) {
  const dialog = useRef(null);
  const titleId = useId();
  useEffect(() => {
    const element = dialog.current;
    element.showModal();
    return () => element.close();
  }, []);
  return html`<dialog ref=${dialog} aria-labelledby=${titleId} onCancel=${onClose}>
    <form class="stack" onSubmit=${(event) => { event.preventDefault(); onSubmit(); }}>
      <h2 id=${titleId}>${title}</h2>
      ${error ? html`<p class="error" role="alert">${error}</p>` : null}
      ${children}
      <div class="actions">
        <button type="button" onClick=${onClose}>${t("cancel")}</button>
        <button type="submit" class="primary" disabled=${disabled}>${submit}</button>
      </div>
    </form>
  </dialog>`;
}
