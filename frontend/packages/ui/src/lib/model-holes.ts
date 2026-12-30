/**
 * Os furos da peça agrupados por tipo (mesmo Ø, mesma profundidade, passante ou cego): é a lista que a
 * pessoa confere contra o desenho ("4 furos Ø 6,00 passantes"). Sem three.js, para ser provada sozinha.
 */
import type { SceneData, SceneHole } from "@foundation/ui/lib/model-scene-data";

export type HoleGroup = {
  diameter: number;
  depth: number;
  through: boolean | null;
  /** Os índices em `data.holes`, na ordem do mapa. */
  holes: number[];
};

// O mapa vem em float com folga de arredondamento: furos iguais diferem lá na terceira casa.
const SAME = 1e-3;

export function sameHole(a: SceneHole, b: SceneHole): boolean {
  return (
    Math.abs(a.diameter - b.diameter) < SAME && Math.abs(a.depth - b.depth) < SAME && a.through === b.through
  );
}

/** Os grupos, do menor Ø para o maior (e, no mesmo Ø, do mais raso para o mais fundo). */
export function holeGroups(data: SceneData | null): HoleGroup[] {
  const groups: HoleGroup[] = [];
  for (const [index, hole] of (data?.holes ?? []).entries()) {
    const group = groups.find((candidate) => sameHole(data!.holes[candidate.holes[0]!]!, hole));
    if (group) group.holes.push(index);
    else groups.push({ diameter: hole.diameter, depth: hole.depth, through: hole.through, holes: [index] });
  }
  return groups.sort((a, b) => a.diameter - b.diameter || a.depth - b.depth);
}

export function holeKind(through: boolean | null): string {
  return through === true ? "Furo passante" : through === false ? "Furo cego" : "Furo";
}
