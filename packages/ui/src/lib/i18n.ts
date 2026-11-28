import { useTranslation } from "react-i18next";
import { enTranslations, type SyncroTranslations } from "../locales/en.js";
import { plTranslations } from "../locales/pl.js";

type NestedKeyOf<T> = {
  [K in keyof T & string]: T[K] extends Record<string, string>
    ? `${K}.${keyof T[K] & string}`
    : never;
}[keyof T & string];

export type SyncroTranslationKey = NestedKeyOf<SyncroTranslations>;

function lookupFallback(lang: string | undefined, key: SyncroTranslationKey): string {
  const dict = lang?.toLowerCase().startsWith("pl") ? plTranslations : enTranslations;
  const [section, field] = key.split(".") as [keyof SyncroTranslations, string];
  const group = dict[section] as Record<string, string> | undefined;
  return group?.[field] ?? key;
}

export function useSyncroTranslation() {
  const { t, i18n } = useTranslation("syncro");

  const translate = (key: SyncroTranslationKey): string => {
    const lang = i18n?.resolvedLanguage ?? i18n?.language;
    if (i18n?.isInitialized && lang && i18n.hasResourceBundle(lang, "syncro")) {
      const val = t(key);
      if (val && val !== key) return val;
    }
    return lookupFallback(lang, key);
  };

  return { t: translate };
}
