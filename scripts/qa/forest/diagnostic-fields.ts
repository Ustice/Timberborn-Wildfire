// Both projection audits use the same key=value records. Each audit owns
// which counters are required and what must have been compared.
export function diagnosticFields(line: string) {
  const fields = new Map<string, string>();
  for (const part of line.split(" ").slice(1)) {
    const [key, value, extra] = part.split("=");
    if (!key || value === undefined || extra !== undefined || fields.has(key))
      throw new Error("Malformed or duplicate diagnostic field " + key);
    fields.set(key, value);
  }

  function count(key: string, label = key) {
    const value = fields.get(key);
    if (!value || !/^\d+$/.test(value) || !Number.isSafeInteger(Number(value)))
      throw new Error("Invalid " + label + " at tick " + fields.get("tick"));
    return Number(value);
  }

  function flag(key: string) {
    const value = fields.get(key);
    if (value !== "True" && value !== "False") throw new Error("Missing diagnostic flag " + key);
    return value === "True";
  }

  return { tick: fields.get("tick"), has: (key: string) => fields.has(key), count, flag };
}
