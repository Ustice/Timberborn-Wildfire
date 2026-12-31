import { requireArchivedProbe } from "../forest/session";

const missing = requireArchivedProbe(Bun.argv[2]);
if (missing) console.log(JSON.stringify(missing));
