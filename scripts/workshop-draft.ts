// Derive review copy from the same text as the screenshot kit. Keep editorial
// notes, links and captions outside the SteamCMD document.
export function workshopDraft(markdown: string, item: string, folder: string, preview: string) {
  function section(heading: string) {
    const parts = markdown.replaceAll("\r\n", "\n").split("\n## " + heading + "\n");
    const value = parts[1]?.split("\n## ")[0].trim();
    if (parts.length !== 2 || !value) throw new Error("Expected one listing section for " + heading);
    return value;
  }
  const description = section("Workshop description").match(/^```text\n([\s\S]+)\n```$/)?.[1];
  if (!description?.trim() || description.includes("```")) throw new Error("Expected a fenced Workshop description");
  if (!/^\d+$/.test(item)) throw new Error("Expected a numeric Workshop item id");
  const fields = {
    appid: "1062090",
    publishedfileid: item,
    contentfolder: folder,
    previewfile: preview,
    visibility: "2",
    title: section("Title"),
    description,
    changenote: section("Change note"),
  };
  const lines = Object.entries(fields).map(([key, value]) => `\t${workshopField(key, value)}`);
  return ['"workshopitem"', "{", ...lines, "}", ""].join("\n");
}

export function workshopField(key: string, value: string) {
  if (/["\\\0]/.test(value)) throw new Error("Unsupported VDF character in " + key);
  return `"${key}"\t\t"${value}"`;
}
