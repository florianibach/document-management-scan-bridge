// Formats stored instants in the browser's configured locale and time zone.
// Optional options.locale/timeZone exist for deterministic tests; the app passes none.
// Date-only values are calendar dates and are never shifted by a time-zone conversion.
export function format(value, mode = "datetime", options = {}) {
    if (typeof value !== "string" || value.length === 0) return "";
    const locale = options.locale ?? undefined;
    const timeZone = options.timeZone ?? undefined;

    if (mode === "date") {
        const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
        if (!match) return "";
        const year = Number(match[1]);
        const month = Number(match[2]);
        const day = Number(match[3]);
        const date = new Date(Date.UTC(year, month - 1, day));
        if (Number.isNaN(date.getTime())
            || date.getUTCFullYear() !== year
            || date.getUTCMonth() !== month - 1
            || date.getUTCDate() !== day) return "";
        return new Intl.DateTimeFormat(locale, { dateStyle: "medium", timeZone: "UTC" }).format(date);
    }

    const instant = new Date(value);
    if (Number.isNaN(instant.getTime())) return "";
    return new Intl.DateTimeFormat(locale, { dateStyle: "short", timeStyle: "short", timeZone }).format(instant);
}
