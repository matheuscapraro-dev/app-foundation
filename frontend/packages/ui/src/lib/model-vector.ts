/** Contas de vetor das medidas do visualizador 3D (em mm, no sistema do glTF). */

import type { Vec3 } from "@foundation/ui/lib/model-scene-data";

export const sub = (a: Vec3, b: Vec3): Vec3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
export const add = (a: Vec3, b: Vec3): Vec3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
export const scale = (a: Vec3, s: number): Vec3 => [a[0] * s, a[1] * s, a[2] * s];
export const dot = (a: Vec3, b: Vec3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
export const cross = (a: Vec3, b: Vec3): Vec3 => [
  a[1] * b[2] - a[2] * b[1],
  a[2] * b[0] - a[0] * b[2],
  a[0] * b[1] - a[1] * b[0],
];
export const length = (a: Vec3) => Math.hypot(a[0], a[1], a[2]);
export const unit = (a: Vec3): Vec3 => scale(a, 1 / (length(a) || 1));

// Direções com menos de ~0,06° de diferença (seno abaixo de 0,001) contam como paralelas.
export const PARALLEL = 1e-3;

export function parallel(a: Vec3, b: Vec3): boolean {
  return length(cross(unit(a), unit(b))) < PARALLEL;
}

export function angleBetween(a: Vec3, b: Vec3): number {
  const cos = Math.min(1, Math.abs(dot(unit(a), unit(b))));
  return (Math.acos(cos) * 180) / Math.PI;
}

/** O pé da perpendicular de `point` na reta (origem, direção). */
export function footOnLine(point: Vec3, origin: Vec3, direction: Vec3): Vec3 {
  const d = unit(direction);
  return add(origin, scale(d, dot(sub(point, origin), d)));
}
