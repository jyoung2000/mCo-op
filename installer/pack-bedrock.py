"""Encode repeated byte ranges between the two stored Geyser jars, without changing the ZIP."""
from pathlib import Path
import hashlib
import json
import struct
import zipfile

root = Path(__file__).parent
info = json.loads((root / "bedrock.json").read_text(encoding="utf-8-sig"))
archive = root / "payload" / info["name"]
data = archive.read_bytes()
if hashlib.sha256(data).hexdigest() != info["hash"].lower():
    raise ValueError("Unexpected Bedrock package")

with zipfile.ZipFile(archive) as bundle:
    first, second = sorted((entry for entry in bundle.infolist()
                            if "/mods/Geyser-" in entry.filename and entry.filename.endswith(".jar")),
                           key=lambda entry: entry.header_offset)

# Positive length = literal bytes. Negative length = copy from an earlier absolute offset.
# Only the second jar can reference the first. Compressed streams can align at any offset.
result = bytearray(struct.pack("<4sI", b"BED1", len(data)))
def literal(start, end):
    if end > start:
        result.extend(struct.pack("<i", end - start))
        result.extend(memoryview(data)[start:end])

def anchors(start, end):
    while True:
        start = data.find(b"\x00", start, end)
        if start == -1:
            return
        yield start
        start += 1

index = {data[i:i+32]: i for i in anchors(first.header_offset, second.header_offset - 32)}
cursor = 0
for pos in anchors(second.header_offset, second.header_offset + second.compress_size):
    if pos < cursor:
        continue
    offset = index.get(data[pos:pos+32])
    if offset is None:
        continue
    limit = min(second.header_offset - offset, len(data) - pos)
    length = 32
    for step in (4096, 256, 16, 1):
        while length + step <= limit and data[offset+length:offset+length+step] == data[pos+length:pos+length+step]:
            length += step
    literal(cursor, pos)
    result.extend(struct.pack("<ii", -length, offset))
    cursor = pos + length
literal(cursor, len(data))
output = archive.with_suffix(".delta")
output.write_bytes(result)
print(f"Bedrock offline bundle: {len(data)} -> {len(result)} bytes")
