// Accès à l'API de même origine et au jeton antiforgery.
import { t } from "./i18n/fr.js";

/**
 * Promesse du jeton antiforgery, réinitialisée après un échec de chargement.
 */
let csrf;

/**
 * Récupère le jeton du service et partage la promesse entre les écritures concurrentes.
 * @returns {Promise<string>} Jeton antiforgery de la session.
 */
async function antiForgery() {
  if (!csrf) {
    csrf = fetch("/api/antiforgery").then(async (response) => {
      if (response.status === 401) window.location.assign("/auth/login");
      if (!response.ok) throw new Error(t("unavailable"));
      return (await response.json()).token;
    }).catch((error) => {
      csrf = undefined;
      throw error;
    });
  }
  return csrf;
}

/**
 * Appelle l’API de même origine et expose les erreurs de validation sous forme structurée.
 * @param {string} path Chemin relatif de l’API.
 * @param {string} [method="GET"] Verbe HTTP.
 * @param {*} [body] Valeur sérialisée en JSON si elle est fournie.
 * @param {AbortSignal} [signal] Signal lié au chargement de l’écran.
 * @returns {Promise<*>} Réponse JSON ou valeur indéfinie si le corps est vide.
 * @throws {Error} La réponse HTTP indique un échec.
 */
export async function request(path, method = "GET", body, signal) {
  const headers = { Accept: "application/json" };
  if (!["GET", "HEAD"].includes(method)) headers["X-CSRF-TOKEN"] = await antiForgery();
  if (body !== undefined) headers["Content-Type"] = "application/json";
  const response = await fetch(path, {
    method, headers, signal, body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (response.status === 401) window.location.assign("/auth/login");
  const isJson = response.headers.get("content-type")?.includes("json");
  const payload = isJson && response.status !== 204 ? await response.json() : undefined;
  if (!response.ok) {
    const error = new Error(payload?.detail ?? t(response.status === 403 ? "forbidden" : "unavailable"));
    error.findings = payload?.errors;
    throw error;
  }
  return payload;
}

/**
 * Construit la query string en omettant les filtres vides.
 * @param {Object<string, *>} fields Paramètres à transmettre.
 * @returns {string} Query string avec son préfixe, ou chaîne vide.
 */
export function params(fields) {
  const query = new URLSearchParams();
  Object.entries(fields).forEach(([key, value]) => {
    if (value !== undefined && value !== "" && value !== null) query.set(key, value);
  });
  return query.size ? "?" + query : "";
}

/**
 * Soumet le formulaire de déconnexion avec le jeton antiforgery.
 * @returns {Promise<void>} Fin de la préparation du formulaire.
 */
export async function signOut() {
  const token = await antiForgery();
  const form = document.createElement("form");
  form.method = "POST";
  form.action = "/auth/logout";
  const input = document.createElement("input");
  input.type = "hidden";
  input.name = "__RequestVerificationToken";
  input.value = token;
  form.append(input);
  document.body.append(form);
  form.submit();
}

/**
 * Télécharge un document JSON et libère l’URL temporaire après le clic.
 * @param {string} name Nom du fichier proposé au téléchargement.
 * @param {*} data Valeur à sérialiser.
 */
export function saveJson(name, data) {
  const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: "application/json" }));
  const link = document.createElement("a");
  link.href = url;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 0);
}
