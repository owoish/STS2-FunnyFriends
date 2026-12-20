"""Reproducible Godot 4 PCK v2 packer; no editor, game files or third-party modules needed."""
from pathlib import Path
import hashlib
import json
import shutil
import struct
import zipfile

ROOT = Path(__file__).resolve().parent
PROJECT = ROOT / 'FunnyFriends'
OUT = ROOT / 'dist'
MOD = OUT / 'FunnyFriends'
MOD.mkdir(parents=True, exist_ok=True)
DOG_OVERLAY = 'scenes/cards/overlays/afflictions/funnyfriends-pink_dog.tscn'

def write_compressed_texture(png_path):
    """Wrap an RGBA8 PNG as a Godot 4 .png.import + GST2 CompressedTexture2D (.ctex)."""
    png_bytes = png_path.read_bytes()
    assert png_bytes[:8] == b'\x89PNG\r\n\x1a\n', png_path
    width, height, bit_depth, color_type = struct.unpack('>IIBB', png_bytes[16:26])
    assert (bit_depth, color_type) == (8, 6), (png_path, bit_depth, color_type)
    imported_dir = png_path.parent / '.imported'
    imported_dir.mkdir(exist_ok=True)
    ctex_path = imported_dir / f'{png_path.stem}.ctex'
    res_ctex = 'res://' + ctex_path.relative_to(PROJECT).as_posix()
    payload = b'PNG ' + png_bytes
    # GST2 flags: DETECT_3D | DETECT_NORMAL | DETECT_ROUGHNESS; data_format=1 (PNG), Image.FORMAT_RGBA8=5.
    header = struct.pack('<4sIIIIIIIIIHHIII', b'GST2', 1, width, height, 0x0D000000, 0xFFFFFFFF, 0, 0, 0, 1, width, height, 0, 5, len(payload))
    ctex_path.write_bytes(header + payload)
    png_path.with_name(png_path.name + '.import').write_text(
        '[remap]\n\nimporter="texture"\ntype="CompressedTexture2D"\n'
        f'path="{res_ctex}"\nmetadata={{\n"vram_texture": false\n}}\n',
        encoding='utf8',
    )


def build_compressed_textures():
    """Import card portraits and relic/power icons via Godot's CompressedTexture2D pipeline."""
    images_dir = PROJECT / 'FunnyFriends/images'
    for stale in images_dir.glob('*.tres'):
        stale.unlink()
    for png_path in sorted(images_dir.glob('*.png')):
        write_compressed_texture(png_path)
    pink_dir = PROJECT / 'FunnyFriends/pink'
    stale_card = pink_dir / 'card.tres'
    if stale_card.exists():
        stale_card.unlink()
    (pink_dir / 'card.png').write_bytes((pink_dir / 'pink_idle_00.png').read_bytes())
    for name in ('card.png', 'pink_idle_00.png', 'ghost_idle_00.png', 'dog.png'):
        write_compressed_texture(pink_dir / name)
    shooters_dir = PROJECT / 'FunnyFriends/shooters'
    if shooters_dir.exists():
        for png_path in sorted(shooters_dir.glob('*.png')):
            write_compressed_texture(png_path)


def build_card_portraits():
    """Keep portrait backing textures separate from PNGs shared with relic and power icons."""
    root = PROJECT / 'FunnyFriends'
    portraits = root / 'portraits'
    portraits.mkdir(exist_ok=True)
    for path in ('images/placeholder', 'images/green-berry', 'images/ripe-green-berry',
                 'images/susies_idea', 'images/cross_bomb', 'images/coconut-card',
                 'images/ed', 'images/angry-user', 'images/homework', 'images/anthony-curse', 'images/stinky-cat',
                 'images/overworld-zealot', 'images/sieve-zealot', 'images/end-zealot', 'images/poison-ball', 'pink/card'):
        base = root / path
        name = base.name
        backing = portraits / f'{name}.png'
        backing.write_bytes(base.with_suffix('.png').read_bytes())
        write_compressed_texture(backing)
        (portraits / f'{name}.tres').write_text(
            '[gd_resource type="AtlasTexture" load_steps=2 format=3]\n\n'
            f'[ext_resource type="Texture2D" path="res://FunnyFriends/portraits/{name}.png" id="1"]\n\n'
            '[resource]\natlas = ExtResource("1")\n',
            encoding='utf8',
        )


def align(value):
    return (value + 15) & ~15

def pack():
    build_compressed_textures()
    build_card_portraits()
    files = []
    # AfflictionModel resolves its overlay from the game's scene directory by model ID.
    for source in sorted([*(PROJECT / 'FunnyFriends').rglob('*'), PROJECT / DOG_OVERLAY]):
        if source.is_file() and source.suffix in {'.tres', '.json', '.tscn', '.gdshader', '.png', '.ogg', '.wav', '.remap', '.import', '.ctex'}:
            path = ('res://' + source.relative_to(PROJECT).as_posix()).encode()
            # PCK paths have a NUL-terminated, 4-byte-padded byte count.
            path += b'\0' * (4 - len(path) % 4)
            files.append((path, source.read_bytes()))
    header = struct.pack('<6IQ', 0x43504447, 2, 4, 5, 1, 0, 0) + bytes(64) + struct.pack('<I', len(files))
    index_size = sum(4 + len(path) + 8 + 8 + 16 + 4 for path, _ in files)
    position = align(len(header) + index_size)
    index, bodies = bytearray(), bytearray(position - len(header) - index_size)
    for path, data in files:
        index += struct.pack('<I', len(path)) + path
        index += struct.pack('<QQ', position, len(data)) + hashlib.md5(data).digest() + struct.pack('<I', 0)
        bodies += data + bytes(align(len(data)) - len(data))
        position += align(len(data))
    output = MOD / 'FunnyFriends.pck'
    output.write_bytes(header + index + bodies)
    verify(output)
    return output

def verify(path):
    data = path.read_bytes()
    magic, version = struct.unpack_from('<II', data)
    assert (magic, version) == (0x43504447, 2)
    count, = struct.unpack_from('<I', data, 96)
    cursor, names = 100, set()
    for _ in range(count):
        size, = struct.unpack_from('<I', data, cursor)
        cursor += 4
        name = data[cursor:cursor+size].rstrip(b'\0').decode()
        cursor += size
        offset, length = struct.unpack_from('<QQ', data, cursor)
        digest = data[cursor+16:cursor+32]
        cursor += 36
        assert name not in names and (name.startswith('res://FunnyFriends/') or name == 'res://' + DOG_OVERLAY)
        names.add(name)
        assert hashlib.md5(data[offset:offset+length]).digest() == digest, name
        if name.endswith('.json'):
            json.loads(data[offset:offset+length])
    assert {'res://FunnyFriends/images/placeholder.png', 'res://FunnyFriends/images/placeholder.png.import', 'res://FunnyFriends/images/.imported/placeholder.ctex'}.issubset(names)
    assert {'res://' + DOG_OVERLAY, 'res://FunnyFriends/pink/dog.png.import',
            'res://FunnyFriends/pink/.imported/dog.ctex', 'res://FunnyFriends/pink/audio/snd_pombark.wav'}.issubset(names)
    assert {'res://FunnyFriends/portraits/wa-wei.tres',
            'res://FunnyFriends/portraits/wa-wei/wa-wei-00.png.import',
            'res://FunnyFriends/portraits/wa-wei/.imported/wa-wei-00.ctex'}.issubset(names)
    portrait = data_at_path(data, 'res://FunnyFriends/portraits/wa-wei.tres').decode()
    assert portrait.startswith('[gd_resource type="AnimatedTexture" ')
    assert portrait.count('type="Texture2D"') == 6 and portrait.count('/duration = 0.040000') == 6
    print(f'PASS: PCK directory, paths, JSON and MD5 validated ({count} files)')


def data_at_path(data, wanted):
    cursor = 100
    for _ in range(struct.unpack_from('<I', data, 96)[0]):
        size, = struct.unpack_from('<I', data, cursor)
        cursor += 4
        name = data[cursor:cursor+size].rstrip(b'\0').decode()
        cursor += size
        offset, length = struct.unpack_from('<QQ', data, cursor)
        cursor += 36
        if name == wanted:
            return data[offset:offset+length]
    raise AssertionError(wanted)

if __name__ == '__main__':
    pack()
    for name, source in {
        'FunnyFriends.dll': PROJECT / 'bin/Release/net9.0/FunnyFriends.dll',
        'FunnyFriends.json': PROJECT / 'FunnyFriends.json',
        'README.md': ROOT / 'README.md',
        'PINK_BOSS.md': ROOT / 'PINK_BOSS.md',
        'TESTING.md': ROOT / 'TESTING.md',
    }.items():
        (MOD / name).write_bytes(source.read_bytes())
    dst_banks = MOD / 'banks'
    if dst_banks.exists():
        shutil.rmtree(dst_banks)
    if (PROJECT / 'banks').exists():
        shutil.copytree(PROJECT / 'banks', dst_banks, dirs_exist_ok=True)
    with zipfile.ZipFile(OUT / 'FunnyFriends.zip', 'w', zipfile.ZIP_DEFLATED) as archive:
        for source in sorted(MOD.rglob('*')):
            if source.is_file():
                archive.write(source, (Path('FunnyFriends') / source.relative_to(MOD)).as_posix())
    repo = ROOT.parent
    with zipfile.ZipFile(OUT / 'FunnyFriends-source.zip', 'w', zipfile.ZIP_DEFLATED) as archive:
        content_desc = repo / 'content desc'
        folders = (ROOT, content_desc) if content_desc.exists() else (ROOT,)
        for folder in folders:
            for source in sorted(folder.rglob('*')):
                relative = source.relative_to(repo)
                if source.is_file() and not {'bin', 'obj', 'dist', 'resource-parsed', '__pycache__'}.intersection(relative.parts):
                    if source.suffix in {'.cs', '.csproj', '.md', '.ps1', '.py', '.gd', '.gdshader', '.json', '.png', '.tres', '.txt', '.tscn', '.ogg', '.wav', '.remap', '.import', '.ctex', '.gif', '.bank'} or source.name == 'latest.log':
                        archive.write(source, relative.as_posix())
    print(f'Built: {OUT / "FunnyFriends.zip"}')
