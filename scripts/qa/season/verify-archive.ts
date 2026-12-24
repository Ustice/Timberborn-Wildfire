import { requireArchivedProbe } from "../forest/session";

const packed = requireArchivedProbe(Bun.argv[2]);
if (packed) console.log(packed);
