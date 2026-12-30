/** Datas para exibição nas telas da casca, em português do Brasil. */
const dateFormatter = new Intl.DateTimeFormat("pt-BR", { dateStyle: "medium" });
const dateTimeFormatter = new Intl.DateTimeFormat("pt-BR", { dateStyle: "medium", timeStyle: "short" });

export const formatDate = (value: string | Date): string => dateFormatter.format(new Date(value));

export const formatDateTime = (value: string | Date): string => dateTimeFormatter.format(new Date(value));
