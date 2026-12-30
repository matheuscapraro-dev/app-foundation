import { describe, expect, it } from "vitest";
import {
  CHUNK_RELOAD_INTERVAL_MS,
  hasNewVersion,
  parsePublishedVersion,
  shouldReloadAfterChunkError,
} from "./model";

describe("parsePublishedVersion", () => {
  it("lê a versão", () => {
    expect(parsePublishedVersion({ version: "abc123" })).toBe("abc123");
  });

  it.each([null, "abc", {}, { version: "" }, { version: 3 }])("ignora %j", (body) => {
    expect(parsePublishedVersion(body)).toBeNull();
  });
});

describe("hasNewVersion", () => {
  it("avisa quando a publicada é outra", () => {
    expect(hasNewVersion("abc", "def")).toBe(true);
  });

  it("não avisa na mesma versão, sem versão publicada ou sem versão na página", () => {
    expect(hasNewVersion("abc", "abc")).toBe(false);
    expect(hasNewVersion("abc", null)).toBe(false);
    expect(hasNewVersion(null, "def")).toBe(false);
  });
});

describe("shouldReloadAfterChunkError", () => {
  it("recarrega na primeira falha e de novo só depois do intervalo", () => {
    expect(shouldReloadAfterChunkError(null, 1_000)).toBe(true);
    expect(shouldReloadAfterChunkError(1_000, 1_000 + CHUNK_RELOAD_INTERVAL_MS - 1)).toBe(false);
    expect(shouldReloadAfterChunkError(1_000, 1_000 + CHUNK_RELOAD_INTERVAL_MS)).toBe(true);
  });
});
