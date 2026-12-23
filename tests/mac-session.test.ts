import { expect, test } from "bun:test";
import { requireLaunchSpace } from "../scripts/qa/forest/mac-session";

test("Mac QA defers at low available space even if the volume reports more free blocks", () => {
  const bsize = 4096;
  const reserve = 16 * 1024 ** 3 / bsize;
  const volume = { bsize, bfree: reserve * 2, bavail: 2702 * 1024 ** 2 / bsize };
  expect(() => requireLaunchSpace(volume)).toThrow("2702 MiB");
  expect(() => requireLaunchSpace({ bsize, bavail: reserve - 1 })).toThrow("16 GiB");
  requireLaunchSpace({ bsize, bavail: reserve });
  requireLaunchSpace({ bsize: 512, bavail: reserve * 8 });
});

test("unusable free space readings cannot clear a Mac QA launch", () => {
  for (const bavail of [0, -1, NaN, Infinity, 2 ** 28 + 0.5])
    expect(() => requireLaunchSpace({ bsize: 4096, bavail })).toThrow();
  expect(() => requireLaunchSpace({ bsize: 0, bavail: 2 ** 40 })).toThrow();
});
