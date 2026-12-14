// Read the small protobuf wire subset used by the checked-in timbermesh model.
// Geometry remains real artifact data; no Blender or installed native runtime is needed.
export function fields(bytes: Buffer, wanted: number): Buffer[] {
  let offset = 0;
  const result: Buffer[] = [];
  const varint = () => {
    let value = 0;
    let shift = 0;
    let byte: number;
    do {
      // Skipped signed fields such as a root parent of -1 occupy ten bytes.
      if (offset === bytes.length || shift > 63) throw new Error("Invalid timbermesh varint");
      byte = bytes[offset++]!;
      value += (byte & 127) * 2 ** shift;
      shift += 7;
    } while (byte & 128);
    return value;
  };
  while (offset < bytes.length) {
    const tag = varint();
    const wire = tag & 7;
    if (wire === 0) { varint(); continue; }
    const length = wire === 2 ? varint() : wire === 5 ? 4 : wire === 1 ? 8 : -1;
    if (length < 0 || offset + length > bytes.length) throw new Error("Invalid timbermesh field");
    if (tag >>> 3 === wanted) result.push(bytes.subarray(offset, offset + length));
    offset += length;
  }
  return result;
}
