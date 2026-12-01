// Montage de React et navigation de l'interface.
import { signOut } from "./api.js";
import { t } from "./i18n/fr.js";
import { html, navIcons, navigate, PageHeader, useEffect, useQuery, useRef, useState } from "./ui.js";
import { ProjectEditor, ProjectsPage, SetEditor } from "./pages/projects.js";
import { ChangesPage, LogsPage, RunDetail, RunsPage } from "./pages/runs.js";
import { HelpPage, SettingsPage } from "./pages/settings.js";

/**
 * Lit la route interne dans le hash et utilise la liste des projets à l’ouverture.
 * @returns {string} Route active.
 */
const currentRoute = () => window.location.hash.slice(1) || "/projets";
/**
 * Thèmes admis dans la préférence locale de l’interface.
 */
const themeChoices = ["light", "dark", "system"];
/**
 * Clé dédiée au thème dans le stockage local du navigateur.
 */
const themeKey = "parcours-sync.theme";
/**
 * Valide la préférence enregistrée, avec le système comme valeur par défaut.
 */
const initialTheme = (() => {
  try {
    const saved = localStorage.getItem(themeKey);
    if (themeChoices.includes(saved)) return saved;
  } catch { /* Le navigateur peut bloquer la persistance. */ }
  return "system";
})();
document.documentElement.dataset.theme = initialTheme;

/**
 * Affiche le sélecteur à choix unique avec des libellés accessibles.
 * @param {Object} props Propriétés du sélecteur.
 * @param {string} props.theme Choix courant.
 * @param {Function} props.onChange Rappel qui applique le choix.
 */
function ThemeSelector({ theme, onChange }) {
  return html`<fieldset class="theme-selector" aria-label=${t("theme")}>
    ${themeChoices.map((value) => html`<label key=${value} title=${t(value)}>
      <input type="radio" name="theme" value=${value} aria-label=${t(value)}
        checked=${theme === value} onChange=${() => onChange(value)}/>
      <span class=${"theme-icon theme-icon--" + value} aria-hidden="true">${{ light: "☀︎", dark: "☾" }[value]}</span>
    </label>`)}
  </fieldset>`;
}

/**
 * Assemble la navigation, l’état de session, les brouillons et les écrans locaux.
 * @returns {React.ReactElement} Racine de l’interface.
 */
function App() {
  const [route, setRoute] = useState(currentRoute);
  const [theme, setTheme] = useState(initialTheme);
  /**
   * Applique la palette immédiatement et enregistre la préférence si le navigateur le permet.
   * @param {string} value Thème sélectionné.
   */
  const changeTheme = (value) => {
    document.documentElement.dataset.theme = value;
    setTheme(value);
    try {
      localStorage.setItem(themeKey, value);
    } catch { /* Le thème reste actif pour cette session. */ }
  };
  const [draft, setDraft] = useState(null);
  const setEditorDirty = useRef(false);
  const [notice, setNotice] = useState(null);
  const status = useQuery("/api/status");
  const account = useQuery("/api/me");
  const admin = account.data?.roles.includes("ParcoursSync.Admin") ?? false;
  useEffect(() => {
    /**
     * Réconcilie le changement de route avec le brouillon avant de déplacer le focus.
     */
    const update = () => {
      const next = currentRoute();
      const prefix = "/projets/" + draft?.id;
      const path = route.split("?")[0];
      const nextPath = next.split("?")[0];
      const leavesProject = draft && (path === prefix || path.startsWith(prefix + "/")) &&
        nextPath !== prefix && !nextPath.startsWith(prefix + "/");
      if (path !== nextPath && ((leavesProject && draft.dirty) || setEditorDirty.current)) {
        if (!window.confirm(t(setEditorDirty.current ? "discardSet" : "leave"))) {
          navigate(route, true);
          return;
        }
        setEditorDirty.current = false;
      }
      if (leavesProject) setDraft(null);
      setRoute(next);
      if (path !== nextPath) {
        window.scrollTo(0, 0);
        const previousFocus = document.activeElement;
        requestAnimationFrame(() => {
          if (document.activeElement === previousFocus || document.activeElement === document.body) {
            document.querySelector("main h1")?.focus({ preventScroll: true });
          }
        });
      }
    };
    /**
     * Demande une confirmation native si un rechargement risque de perdre un brouillon.
     * @param {BeforeUnloadEvent} event Événement de sortie du document.
     */
    const warn = (event) => {
      if (draft?.dirty || setEditorDirty.current) {
        event.preventDefault();
        event.returnValue = t("leave");
      }
    };
    window.addEventListener("hashchange", update);
    window.addEventListener("beforeunload", warn);
    return () => {
      window.removeEventListener("hashchange", update);
      window.removeEventListener("beforeunload", warn);
    };
  }, [draft, route]);
  useEffect(() => {
    if (!notice) return;
    const timeout = setTimeout(() => setNotice(null), 4500);
    return () => clearTimeout(timeout);
  }, [notice]);

  const [path, query] = route.split("?", 2);
  const [, group, id, page, subId] = path.split("/");
  const editorProps = { id, admin, draft, setDraft, notify: setNotice };
  let content;
  if (group === "projets" && page === "sets" && subId) content = html`<${SetEditor} key=${subId} ...${editorProps} setId=${subId} dirtyRef=${setEditorDirty}/>`;
  else if (group === "projets" && id) content = html`<${ProjectEditor} key=${id} ...${editorProps} activeTab=${new URLSearchParams(query).get("tab")}
    routeQuery=${new URLSearchParams(query)}/>`;
  else if (group === "projets") content = html`<${ProjectsPage} admin=${admin} notify=${setNotice}/>`;
  else if (group === "executions" && page === "sets") content = html`<${ChangesPage} key=${route} id=${id} setId=${subId}
    initialType=${new URLSearchParams(query).get("type")}/>`;
  else if (group === "executions" && page === "journal") content = html`<${LogsPage} key=${id} id=${id} notify=${setNotice}/>`;
  else if (group === "executions" && id) content = html`<${RunDetail} key=${id} id=${id} admin=${admin} notify=${setNotice}/>`;
  else if (group === "executions") content = html`<${RunsPage}/>`;
  else if (group === "parametres") content = html`<${SettingsPage} admin=${admin} notify=${setNotice}/>`;
  else if (group === "aide") content = html`<${HelpPage} topic=${id} theme=${theme}/>`;
  else content = html`<${PageHeader} section="help" title=${t("missing")}/>`;

  const links = [["projets", "projects"], ["executions", "runs"], ["parametres", "settings"], ["aide", "help"]];
  return html`<div>
    <a class="skip-link" href="#main" onClick=${(event) => { event.preventDefault(); document.getElementById("main").focus(); }}>${t("skip")}</a>
    <header class="site-header"><div class="header-inner">
      <a class="brand" href="#/projets" aria-label=${t("app")}><img src="/img/parcours.svg" alt="Parcours"/> <span>Sync</span></a>
      <nav class="site-nav" aria-label=${t("nav")}>${links.map(([link, label]) => html`<a key=${link}
        href=${"#/" + link} aria-current=${group === link ? "page" : undefined}><span class="nav-icon" aria-hidden="true">${navIcons[label]}</span>${t(label)}</a>`)}</nav>
      <div class="site-controls">
        <${ThemeSelector} theme=${theme} onChange=${changeTheme}/>
        ${account.data?.name ? html`<div class="account"><span>${account.data.name}</span>
          <button type="button" onClick=${async () => {
            try { await signOut(); }
            catch (error) { setNotice(error.message); }
          }}>${t("signOut")}</button></div>` : null}
      </div>
    </div></header>
    ${status.data && !status.data.entra ? html`<div class="banner"><div class="banner-inner">
      <strong>${t("anonymous")}</strong> · ${t(status.data.allowAnonymousRemote ? "remote" : "localOnly")}
      <a href="#/aide/entra"> ${t("secure")}</a>
    </div></div>` : null}
    <main id="main" tabIndex="-1">
      ${status.error || account.error ? html`<p class="error" role="alert">${status.error ?? account.error}
        <button type="button" onClick=${() => { status.refresh(); account.refresh(); }}>${t("retry")}</button></p>` : content}
    </main>
    <div aria-live="polite">${notice ? html`<div class="toast" role="status">${notice}</div>` : null}</div>
  </div>`;
}

ReactDOM.createRoot(document.getElementById("root")).render(html`<${App}/>`);
