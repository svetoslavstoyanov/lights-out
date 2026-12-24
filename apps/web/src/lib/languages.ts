import { locales } from "#lib/paraglide/runtime.js";

/** Shows texts that are not translated. Only for tests, never offered to players. */
export const testLanguage = "en-XA";

/** Languages that players can choose. Add one in project.inlang/settings.json. */
export const playerLanguages = locales.filter((locale) => locale !== testLanguage);
