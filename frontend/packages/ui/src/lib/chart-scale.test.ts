import { describe, expect, it } from "vitest";
import { niceTicks } from "./chart-scale";

describe("niceTicks", () => {
  it("covers the largest value with round steps", () => {
    expect(niceTicks(3_700)).toEqual([0, 1_000, 2_000, 3_000, 4_000]);
    expect(niceTicks(9)).toEqual([0, 2.5, 5, 7.5, 10]);
    expect(niceTicks(0.3)).toEqual([0, 0.1, 0.2, 0.3]);
  });

  it("keeps counts whole", () => {
    expect(niceTicks(2, { integers: true })).toEqual([0, 1, 2]);
    expect(niceTicks(9, { integers: true })).toEqual([0, 5, 10]);
  });

  it("draws an empty axis when there is nothing", () => {
    expect(niceTicks(0)).toEqual([0, 1]);
  });
});
