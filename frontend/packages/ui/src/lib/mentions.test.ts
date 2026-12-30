import { describe, expect, it } from "vitest";
import { findMentionQuery, initials, insertMention, matchPeople } from "./mentions";

const PEOPLE = [
  { id: "1", name: "Ana Souza" },
  { id: "2", name: "Ana Paula Lima" },
  { id: "3", name: "Bruno Sá" },
  { id: "4", name: "Rosana Diniz" },
];

describe("menções no texto", () => {
  it("acha o @ sendo digitado no começo, depois de espaço ou de um parêntese", () => {
    expect(findMentionQuery("@an", 3)).toEqual({ start: 0, end: 3, query: "an" });
    expect(findMentionQuery("fala com @Ana So", 16)).toEqual({ start: 9, end: 16, query: "Ana So" });
    expect(findMentionQuery("(@br", 4)).toEqual({ start: 1, end: 4, query: "br" });
    expect(findMentionQuery("só o @", 6)).toEqual({ start: 5, end: 6, query: "" });
  });

  it("não abre menção em e-mail, depois de espaço logo após o @, nem atravessa linha", () => {
    expect(findMentionQuery("ana@empresa", 11)).toBeNull();
    expect(findMentionQuery("@ ana", 5)).toBeNull();
    expect(findMentionQuery("@ana\nsegunda linha", 18)).toBeNull();
    expect(findMentionQuery("sem arroba", 10)).toBeNull();
  });

  it("só olha o que vem antes do cursor", () => {
    expect(findMentionQuery("@ana e mais texto", 4)).toEqual({ start: 0, end: 4, query: "ana" });
  });

  it("sugere sem acento nem maiúscula, quem começa pelo termo primeiro", () => {
    expect(matchPeople(PEOPLE, "ana").map((person) => person.name)).toEqual(["Ana Souza", "Ana Paula Lima"]);
    expect(matchPeople(PEOPLE, "sa").map((person) => person.name)).toEqual(["Bruno Sá"]);
    expect(matchPeople(PEOPLE, "ana  pau").map((person) => person.name)).toEqual(["Ana Paula Lima"]);
    expect(matchPeople(PEOPLE, "").length).toBe(4);
    expect(matchPeople(PEOPLE, "zé")).toEqual([]);
  });

  it("põe o nome no lugar do que foi digitado, com um espaço para seguir escrevendo", () => {
    expect(insertMention("oi @an", findMentionQuery("oi @an", 6)!, PEOPLE[0]!)).toEqual({
      text: "oi @Ana Souza ",
      caret: 14,
    });
    expect(insertMention("oi @an, tudo bem", findMentionQuery("oi @an, tudo bem", 6)!, PEOPLE[0]!)).toEqual({
      text: "oi @Ana Souza, tudo bem",
      caret: 13,
    });
    expect(insertMention("oi @an tudo", findMentionQuery("oi @an tudo", 6)!, PEOPLE[0]!)).toEqual({
      text: "oi @Ana Souza tudo",
      caret: 13,
    });
  });

  it("as iniciais pegam o primeiro e o último nome", () => {
    expect(initials("Ana Paula Lima")).toBe("AL");
    expect(initials("bruno")).toBe("B");
  });
});
