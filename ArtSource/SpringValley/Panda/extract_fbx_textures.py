"""판다 FBX에 내장된 원본 PNG를 수정 없이 추출합니다."""
from pathlib import Path
import struct

root = Path(__file__).resolve().parents[3]
source = root / 'Assets/Characters/Panda/Source/GoldenPanda_Source.fbx'
output = source.parent / 'Textures'
data = source.read_bytes()
version = struct.unpack_from('<I', data, 23)[0]
header = '<QQQB' if version >= 7500 else '<IIIB'
header_size = struct.calcsize(header)

def read_property(pos):
    kind = chr(data[pos]); pos += 1
    if kind in 'YCFDIL':
        fmt = {'Y':'h', 'C':'?', 'F':'f', 'D':'d', 'I':'i', 'L':'q'}[kind]
        return struct.unpack_from('<' + fmt, data, pos)[0], pos + struct.calcsize(fmt)
    if kind in 'SR':
        size = struct.unpack_from('<I', data, pos)[0]; pos += 4
        value = data[pos:pos + size]
        return value.decode('utf-8', 'replace') if kind == 'S' else value, pos + size
    if kind in 'fdlibc':
        count, encoding, size = struct.unpack_from('<III', data, pos)
        return None, pos + 12 + size
    raise ValueError(kind)

def read_node(pos):
    end, count, length, name_length = struct.unpack_from(header, data, pos)
    if not end:
        return None, pos + header_size
    pos += header_size
    name = data[pos:pos + name_length].decode(); pos += name_length
    properties, children = [], []
    for _ in range(count):
        value, pos = read_property(pos); properties.append(value)
    while pos < end - header_size:
        child, pos = read_node(pos)
        if child: children.append(child)
    return (name, properties, children), end

def extract(node):
    name, properties, children = node
    if name == 'Video':
        fields = {n: p for n, p, c in children}
        if 'Content' in fields and 'RelativeFilename' in fields:
            filename = Path(fields['RelativeFilename'][0]).name
            target = output / filename
            content = fields['Content'][0]
            if not content.startswith(b'\x89PNG\r\n\x1a\n'):
                raise ValueError('Expected embedded PNG')
            output.mkdir(parents=True, exist_ok=True)
            if target.exists() and target.read_bytes() != content:
                raise FileExistsError(target)
            target.write_bytes(content)
            print(filename, len(content))
    for child in children: extract(child)

position = 27
while position + header_size < len(data):
    node, position = read_node(position)
    if node is None: break
    extract(node)
