// Réglages locaux et documentation servie avec l'application.
import { request } from "../api.js";
import { t } from "../i18n/fr.js";
import { Field, html, Metrics, PageHeader, QueryState, useAction, useEffect, useQuery, useRef, useState } from "../ui.js";

/**
 * Présente les réglages publics et l’édition de la rétention aux administrateurs.
 * @param {Object} props Droits de l’utilisateur et rappel de notification.
 */
export function SettingsPage({ admin, notify }) {
  const query = useQuery("/api/settings");
  const action = useAction(notify);
  const [days, setDays] = useState(null);
  useEffect(() => { if (query.data) setDays(query.data.retentionDays); }, [query.data]);
  const data = query.data;
  return html`<section class="stack">
    <${PageHeader} section="settings" title=${t("settings")}/>
    <${QueryState} query=${query}>
      <div class="panel stack">
        <div class="section-heading"><h2>${t("instance")}</h2>
          ${admin ? html`<button type="button" disabled=${action.working} onClick=${() => action.act(async () => {
            await request("/api/storage/test", "POST");
            notify(t("connected"));
          })}>${t("test")}</button>` : null}
        </div>
        <${Metrics} values=${[
          [t("storage"), data?.provider === "sqlserver" ? "SQL Server" : "SQLite"],
          [t("auth"), t(data?.entra ? "entra" : "disabled")],
          [t("version"), data?.version],
          [t("serverZone"), data?.timeZone],
        ]}/>
      </div>
      <form class="panel stack" onSubmit=${(event) => {
        event.preventDefault();
        if (admin) action.act(async () => {
          await request("/api/settings/retention", "PUT", { days });
          query.refresh(); notify(t("done"));
        });
      }}>
        <h2>${t("history")}</h2>
        <fieldset class="toolbar" disabled=${!admin}>
          <${Field} label=${t("retention")} type="number" numberValue required min=${1} hint=${t("retentionHint")}
            value=${days} onValue=${setDays}/>
          ${admin ? html`<button type="submit" class="primary" disabled=${action.working || days === data?.retentionDays || days < 1}>${t("save")}</button>` : null}
        </fieldset>
      </form>
    </${QueryState}>
  </section>`;
}

/**
 * Navigue entre les articles intégrés et applique le thème au document d’aide embarqué.
 * @param {Object} props Rubrique sélectionnée et thème de l’interface.
 */
export function HelpPage({ topic, theme }) {
  const topics = { entra: "entra", sets: "setFormat", securite: "security", licences: "libraries" };
  const selected = Object.hasOwn(topics, topic) ? topic : "entra";
  const frame = useRef(null);
  /**
   * Synchronise le thème du document d’aide après son chargement ou un changement de préférence.
   */
  const applyTheme = () => {
    const root = frame.current?.contentDocument?.documentElement;
    if (root) root.dataset.theme = theme;
  };
  useEffect(applyTheme, [theme]);
  return html`<section class="stack">
    <${PageHeader} section="help" title=${t("help")}/>
    <div class="help-layout">
      <nav class="panel help-nav" aria-label=${t("helpTopic")}>
        ${Object.entries(topics).map(([key, label]) => html`<a key=${key} class="button quiet"
          href=${"#/aide/" + key} aria-current=${key === selected ? "page" : undefined}>${t(label)}</a>`)}
      </nav>
      <iframe class="help-frame" ref=${frame} onLoad=${applyTheme} title=${t(topics[selected])} src=${"/api/help/" + selected}></iframe>
    </div>
  </section>`;
}
