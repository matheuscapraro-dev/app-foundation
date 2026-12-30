// Leitura dos tokens DTCG e conversão para CSS. Funções puras, com provas em lib.test.mjs.

const isToken = (node) => node !== null && typeof node === "object" && "$value" in node;

/** Percorre um grupo e devolve os tokens "folha" como [caminho, token], herdando o `$type` do grupo. */
export function flatten(group, path = [], inheritedType = undefined) {
  const type = group.$type ?? inheritedType;
  if (isToken(group)) {
    return [[path, { ...group, $type: type }]];
  }

  return Object.entries(group)
    .filter(([key]) => !key.startsWith("$"))
    .flatMap(([key, child]) => flatten(child, [...path, key], type));
}

function lookup(root, reference) {
  const node = reference.split(".").reduce((current, key) => current?.[key], root);
  if (!isToken(node)) {
    throw new Error(`Referência de token não encontrada: {${reference}}`);
  }
  return node;
}

/**
 * Resolve aliases (`{grupo.token}`), inclusive em cadeia, até chegar a um valor concreto. Entra
 * também em valores compostos: a cor de uma sombra pode ser um alias.
 */
export function resolve(root, value, seen = []) {
  if (Array.isArray(value)) {
    return value.map((item) => resolve(root, item, seen));
  }
  if (value !== null && typeof value === "object") {
    return Object.fromEntries(Object.entries(value).map(([key, item]) => [key, resolve(root, item, seen)]));
  }

  const alias = typeof value === "string" ? /^\{(.+)\}$/.exec(value) : null;
  if (!alias) {
    return value;
  }

  const reference = alias[1];
  if (seen.includes(reference)) {
    throw new Error(`Referência circular entre tokens: ${[...seen, reference].join(" → ")}`);
  }
  return resolve(root, lookup(root, reference).$value, [...seen, reference]);
}

const number = (value) => String(Number(value.toFixed(4)));

/** Valor de um token no formato que o CSS entende. */
export function toCss(type, value) {
  switch (type) {
    case "color": {
      if (value.colorSpace !== "oklch") {
        throw new Error(`Espaço de cor não suportado: ${value.colorSpace} (use oklch).`);
      }
      const [lightness, chroma, hue] = value.components;
      const alpha = value.alpha === undefined || value.alpha === 1 ? "" : ` / ${number(value.alpha * 100)}%`;
      return `oklch(${number(lightness)} ${number(chroma)} ${number(hue)}${alpha})`;
    }
    case "dimension":
    case "duration":
      return `${number(value.value)}${value.unit}`;
    case "cubicBezier":
      return `cubic-bezier(${value.map(number).join(", ")})`;
    case "fontFamily":
      // Nomes de fonte vão entre aspas; palavras-chave do CSS (sans-serif, system-ui...) não.
      return [value]
        .flat()
        .map((family) => (/^[a-z-]+$/.test(family) ? family : `"${family}"`))
        .join(", ");
    case "shadow":
      // Uma camada ou várias, cada uma como "x y desfoque espalhamento cor".
      return [value]
        .flat()
        .map((layer) =>
          [layer.offsetX, layer.offsetY, layer.blur, layer.spread]
            .map((length) => toCss("dimension", length))
            .concat(toCss("color", layer.color))
            .join(" "),
        )
        .join(", ");
    default:
      throw new Error(`Tipo de token não suportado: ${type}`);
  }
}

/** oklch → sRGB linear, cada canal entre 0 e 1. O que cai fora do sRGB é cortado para a borda. */
function linearSrgb({ components: [lightness, chroma, hue] }) {
  const a = chroma * Math.cos((hue * Math.PI) / 180);
  const b = chroma * Math.sin((hue * Math.PI) / 180);

  const l = (lightness + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const m = (lightness - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const s = (lightness - 0.0894841775 * a - 1.291485548 * b) ** 3;

  const clamp = (channel) => Math.min(1, Math.max(0, channel));
  return [
    clamp(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
    clamp(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
    clamp(-0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s),
  ];
}

/** oklch → luminância relativa (WCAG), para conferir contraste entre texto e fundo. */
export function luminance(color) {
  const [red, green, blue] = linearSrgb(color);
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

/**
 * oklch → "#rrggbb" em sRGB, para o que não lê o CSS do tema: manifesto do PWA, `theme-color`,
 * ícone, e-mail. A transparência não entra: cor translúcida não tem hexadecimal que sirva sozinho.
 */
export function toHex(color) {
  const encode = (channel) => (channel <= 0.0031308 ? 12.92 * channel : 1.055 * channel ** (1 / 2.4) - 0.055);
  const byte = (channel) =>
    Math.round(encode(channel) * 255)
      .toString(16)
      .padStart(2, "0");

  return `#${linearSrgb(color).map(byte).join("")}`;
}

/** Razão de contraste WCAG entre duas cores (de 1 a 21). */
export function contrast(first, second) {
  const [lighter, darker] = [luminance(first), luminance(second)].sort((x, y) => y - x);
  return (lighter + 0.05) / (darker + 0.05);
}

/** Os temas completos. Os demais grupos de `theme` são paletas que redefinem só parte deles. */
export const BASE_THEMES = ["light", "dark"];

/** As paletas (identidades visuais além da padrão), na ordem do arquivo. */
export function paletteNames(tokens) {
  return Object.keys(tokens.theme).filter((key) => !key.startsWith("$") && !BASE_THEMES.includes(key));
}

const byName = (group) => Object.fromEntries(flatten(group).map(([path, token]) => [path.join("-"), token]));

/**
 * As cores de um modo (claro ou escuro) como `{ nome: token }`, com o que a paleta redefine por cima.
 * Sem paleta, é o tema padrão.
 */
export function themeColors(tokens, mode, palette = undefined) {
  const base = byName(tokens.theme[mode]);
  return palette ? { ...base, ...byName(tokens.theme[palette][mode]) } : base;
}
