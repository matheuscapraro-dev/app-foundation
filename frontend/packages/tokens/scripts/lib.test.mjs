import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { BASE_THEMES, contrast, flatten, paletteNames, resolve, themeColors, toCss, toHex } from "./lib.mjs";

const tokens = JSON.parse(readFileSync(new URL("../src/tokens.json", import.meta.url), "utf8"));

describe("leitura dos tokens", () => {
  it("achata grupos herdando o tipo e ignora as chaves $", () => {
    const flat = flatten({
      $type: "color",
      $description: "ignorado",
      a: { $value: 1 },
      grupo: { b: { $value: 2, $type: "dimension" } },
    });

    expect(flat).toEqual([
      [["a"], { $value: 1, $type: "color" }],
      [["grupo", "b"], { $value: 2, $type: "dimension" }],
    ]);
  });

  it("resolve aliases em cadeia e acusa referência quebrada ou circular", () => {
    const root = {
      base: { $value: "valor" },
      meio: { $value: "{base}" },
      ponta: { $value: "{meio}" },
      a: { $value: "{b}" },
      b: { $value: "{a}" },
    };

    expect(resolve(root, "{ponta}")).toBe("valor");
    expect(() => resolve(root, "{nao.existe}")).toThrow(/não encontrada/);
    expect(() => resolve(root, "{a}")).toThrow(/circular/);
  });

  it("converte cada tipo para CSS", () => {
    expect(toCss("color", { colorSpace: "oklch", components: [0.51, 0.2, 277] })).toBe("oklch(0.51 0.2 277)");
    expect(toCss("color", { colorSpace: "oklch", components: [1, 0, 0], alpha: 0.1 })).toBe(
      "oklch(1 0 0 / 10%)",
    );
    expect(toCss("dimension", { value: 0.625, unit: "rem" })).toBe("0.625rem");
    expect(toCss("duration", { value: 200, unit: "ms" })).toBe("200ms");
    expect(toCss("cubicBezier", [0.16, 1, 0.3, 1])).toBe("cubic-bezier(0.16, 1, 0.3, 1)");
    expect(() => toCss("color", { colorSpace: "srgb", components: [1, 1, 1] })).toThrow(/não suportado/);
  });

  it("converte oklch para hexadecimal sRGB, cortando o que sai do sRGB", () => {
    const oklch = (...components) => ({ colorSpace: "oklch", components });

    expect(toHex(oklch(1, 0, 0))).toBe("#ffffff");
    expect(toHex(oklch(0, 0, 0))).toBe("#000000");
    expect(toHex(oklch(0.627955, 0.257683, 29.2339))).toBe("#ff0000");
    expect(toHex(oklch(0.452014, 0.313214, 264.052))).toBe("#0000ff");
    // Croma impossível no sRGB: os canais param em 0 e 255 em vez de estourar.
    expect(toHex(oklch(0.7, 0.5, 145))).toMatch(/^#[0-9a-f]{6}$/);
  });

  it("escreve famílias de fonte com aspas só nos nomes próprios", () => {
    expect(toCss("fontFamily", ["Geist Variable", "ui-sans-serif", "sans-serif"])).toBe(
      '"Geist Variable", ui-sans-serif, sans-serif',
    );
    expect(toCss("fontFamily", "Inter")).toBe('"Inter"');
  });

  it("escreve sombras de uma ou várias camadas", () => {
    const px = (value) => ({ value, unit: "px" });
    const black = (alpha) => ({ colorSpace: "oklch", components: [0, 0, 0], alpha });
    const layer = (y, blur, spread, alpha) => ({
      color: black(alpha),
      offsetX: px(0),
      offsetY: px(y),
      blur: px(blur),
      spread: px(spread),
    });

    expect(toCss("shadow", layer(1, 2, 0, 0.05))).toBe("0px 1px 2px 0px oklch(0 0 0 / 5%)");
    expect(toCss("shadow", [layer(4, 6, -1, 0.1), layer(2, 4, -2, 0.1)])).toBe(
      "0px 4px 6px -1px oklch(0 0 0 / 10%), 0px 2px 4px -2px oklch(0 0 0 / 10%)",
    );
  });

  it("resolve aliases dentro de valores compostos (a cor de uma sombra)", () => {
    const root = { preto: { $value: { colorSpace: "oklch", components: [0, 0, 0] } } };

    expect(resolve(root, [{ color: "{preto}", blur: { value: 2, unit: "px" } }])).toEqual([
      { color: { colorSpace: "oklch", components: [0, 0, 0] }, blur: { value: 2, unit: "px" } },
    ]);
  });

  it("todo token de fonte e de sombra do arquivo real vira CSS válido", () => {
    for (const group of [tokens.typography.font, tokens.elevation]) {
      for (const [path, token] of flatten(group)) {
        expect(toCss(token.$type, resolve(tokens, token.$value)), path.join(".")).toMatch(/\S/);
      }
    }
  });
});

describe("temas", () => {
  const names = (group) => flatten(group).map(([path]) => path.join("-"));
  // Cada modo de cada paleta, inclusive a padrão: [rótulo, modo, paleta].
  const variants = [undefined, ...paletteNames(tokens)].flatMap((palette) =>
    BASE_THEMES.map((mode) => [palette ? `${palette} ${mode}` : mode, mode, palette]),
  );

  it("o escuro define exatamente as mesmas cores do claro", () => {
    expect(names(tokens.theme.dark)).toEqual(names(tokens.theme.light));
  });

  it("uma paleta redefine as mesmas cores no claro e no escuro, todas existentes", () => {
    for (const palette of paletteNames(tokens)) {
      const light = names(tokens.theme[palette].light);

      expect(names(tokens.theme[palette].dark), palette).toEqual(light);
      expect(names(tokens.theme.light), palette).toEqual(expect.arrayContaining(light));
    }
  });

  it("a fonte de uma paleta só troca famílias que existem e vira CSS válido", () => {
    for (const palette of paletteNames(tokens)) {
      for (const [path, token] of flatten(tokens.theme[palette].font ?? {})) {
        expect(Object.keys(tokens.typography.font), palette).toContain(path.join("-"));
        expect(toCss(token.$type, resolve(tokens, token.$value)), path.join("-")).toMatch(/\S/);
      }
    }
  });

  it("a paleta troca só o que redefine e herda o resto do modo", () => {
    const root = {
      theme: {
        light: { $type: "color", primary: { $value: "a" }, background: { $value: "b" } },
        dark: { $type: "color", primary: { $value: "c" }, background: { $value: "d" } },
        marca: { dark: { $type: "color", primary: { $value: "e" } } },
      },
    };

    expect(themeColors(root, "dark", "marca")).toEqual({
      primary: { $value: "e", $type: "color" },
      background: { $value: "d", $type: "color" },
    });
    expect(themeColors(root, "dark").primary.$value).toBe("c");
  });

  // Texto sobre o seu fundo precisa de contraste AA (4,5:1). Um tema de cliente novo que deixe
  // um botão ilegível quebra aqui, não na tela do cliente.
  const pairs = [
    ["foreground", "background"],
    ["card-foreground", "card"],
    ["popover-foreground", "popover"],
    ["primary-foreground", "primary"],
    ["secondary-foreground", "secondary"],
    ["muted-foreground", "background"],
    // O chão do app: título, descrição e texto apagado de uma tela ficam direto sobre ele.
    ["foreground", "canvas"],
    ["muted-foreground", "canvas"],
    ["muted-foreground", "muted"],
    ["accent-foreground", "accent"],
    ["sidebar-foreground", "sidebar"],
    ["sidebar-accent-foreground", "sidebar-accent"],
    // O texto apagado da barra lateral (o nome do produto, o e-mail) usa a própria cor dela.
    ["sidebar-foreground", "sidebar-accent"],
    // Token de componente: o texto das colunas do quadro fica sobre o fundo delas.
    ["foreground", "kanban-column"],
    ["muted-foreground", "kanban-column"],
    // Tokens de componente do chat: o texto e a hora ficam sobre os balões.
    ["foreground", "chat-incoming"],
    ["foreground", "chat-outgoing"],
    ["muted-foreground", "chat-incoming"],
    ["muted-foreground", "chat-outgoing"],
    // Cores usadas também como texto (links, avisos, selos) sobre o fundo da página.
    ["primary", "background"],
    ["destructive", "background"],
    ["success", "background"],
    ["warning", "background"],
    ["info", "background"],
    ["whatsapp", "background"],
    // E sobre o chão do app, onde ficam os links e os avisos fora de um cartão.
    ["primary", "canvas"],
    ["destructive", "canvas"],
    ["success", "canvas"],
    ["warning", "canvas"],
    ["info", "canvas"],
    ["whatsapp", "canvas"],
  ];

  it.each(
    variants.flatMap(([label, mode, palette]) =>
      pairs.map(([text, surface]) => [label, text, surface, mode, palette]),
    ),
  )("%s: %s sobre %s tem contraste AA", (_label, text, surface, mode, palette) => {
    const colors = themeColors(tokens, mode, palette);
    const color = (name) => resolve(tokens, colors[name].$value);

    expect(contrast(color(text), color(surface))).toBeGreaterThanOrEqual(4.5);
  });
});
