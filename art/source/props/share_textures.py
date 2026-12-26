"""Keeps one copy of every picture the props share.

Each prop's GLB carries the pictures of its materials, and Godot takes them out into files of the prop's own: twenty
walnut props would hold the walnut twenty times over, on the disk and on the graphics card. This moves pictures that
more than one prop uses to game/art/props/textures/, writes the materials that use them to game/art/props/materials/
(or beside the prop, when only that prop has the material), and maps each GLB to them in its .import file.

Run from the repo root once Godot has imported a new prop, then import again:
    python art/source/props/share_textures.py

build_props.py calls refresh() after it exports a prop, so a picture painted anew reaches its shared copy.
Needs nothing but the standard library, so it also runs inside Blender.
"""

from __future__ import annotations

import collections
import glob
import hashlib
import json
import os
import re
import struct

GAME = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "game"))
PROPS = os.path.join(GAME, "art", "props")
MATERIALS = os.path.join(PROPS, "materials")
TEXTURES = os.path.join(PROPS, "textures")
SUFFIX = {"image/jpeg": ".jpg", "image/png": ".png"}
KNOWN = {"name", "pbrMetallicRoughness", "normalTexture", "emissiveTexture", "emissiveFactor", "alphaMode", "alphaCutoff",
         "doubleSided", "extensions"}


# ------------------------------------------------------------------ reading a GLB
class Picture:
    def __init__(self, name: str, data: bytes) -> None:
        self.name, self.data, self.key = name, data, hashlib.sha256(data).hexdigest()


class Material:
    """A textured material as Godot's importer would make it: its .tres lines, and the picture in each slot."""

    def __init__(self, m: dict, picture) -> None:
        self.name = m["name"]
        self.slots: dict[str, Picture] = {}
        self.lines: list[str] = []
        unknown = set(m) - KNOWN | set(m.get("extensions", {})) - {"KHR_materials_emissive_strength"}
        pbr = m.get("pbrMetallicRoughness", {})
        if "baseColorFactor" in pbr:
            self.lines.append(f"albedo_color = {colour(pbr['baseColorFactor'])}")
        self._slot("albedo_texture", pbr.get("baseColorTexture"), picture)
        self.lines.append(f"metallic = {number(pbr.get('metallicFactor', 1.0))}")
        self.lines.append(f"roughness = {number(pbr.get('roughnessFactor', 1.0))}")
        if "metallicRoughnessTexture" in pbr:
            self._slot("metallic_texture", pbr["metallicRoughnessTexture"], picture)
            self.lines.append("metallic_texture_channel = 2")
            self._slot("roughness_texture", pbr["metallicRoughnessTexture"], picture)
            self.lines.append("roughness_texture_channel = 1")
        if "normalTexture" in m:
            self.lines.append("normal_enabled = true")
            self.lines.append(f"normal_scale = {number(m['normalTexture'].get('scale', 1.0))}")
            self._slot("normal_texture", m["normalTexture"], picture)
        if "emissiveFactor" in m or "emissiveTexture" in m:
            strength = m.get("extensions", {}).get("KHR_materials_emissive_strength", {}).get("emissiveStrength", 1.0)
            self.lines += ["emission_enabled = true", f"emission = {colour([*m.get('emissiveFactor', (0, 0, 0)), 1.0])}",
                           f"emission_energy_multiplier = {number(strength)}", "emission_operator = 1"]
            self._slot("emission_texture", m.get("emissiveTexture"), picture)
        if m.get("alphaMode") == "MASK":
            self.lines += ["transparency = 2", f"alpha_scissor_threshold = {number(m.get('alphaCutoff', 0.5))}"]
        if m.get("doubleSided"):
            self.lines.append("cull_mode = 2")
        if self.slots and (unknown or m.get("alphaMode") == "BLEND"):
            raise SystemExit(f"{self.name}: this script cannot write {sorted(unknown) or 'a blended material'} yet")

    def _slot(self, slot: str, texture: dict | None, picture) -> None:
        if texture is None:
            return
        if set(texture) - {"index", "scale"}:
            raise SystemExit(f"{self.name}: this script cannot write {sorted(texture)} yet")
        self.slots[slot] = picture(texture["index"])
        self.lines.append(slot)

    @property
    def key(self) -> tuple:
        return (self.name, *(f"{line}={self.slots[line].key}" if line in self.slots else line for line in self.lines))


def colour(linear) -> str:
    srgb = [12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055 for c in linear[:3]]
    return f"Color({', '.join(number(c) for c in (*srgb, linear[3]))})"


def number(x: float) -> str:
    return f"{x:.6g}"


def read(glb: str) -> list[Material]:
    """The textured materials of a GLB."""
    with open(glb, "rb") as f:
        data = f.read()
    n = struct.unpack_from("<I", data, 12)[0]
    j, blob = json.loads(data[20:20 + n]), data[28 + n:]

    def picture(texture: int) -> Picture:
        image = j["images"][j["textures"][texture]["source"]]
        view = j["bufferViews"][image["bufferView"]]
        start = view.get("byteOffset", 0)
        return Picture(image["name"] + SUFFIX[image["mimeType"]], blob[start:start + view["byteLength"]])

    return [m for m in (Material(x, picture) for x in j.get("materials", [])) if m.slots]


# ------------------------------------------------------------------ the project's files
def res(path: str) -> str:
    return "res://" + os.path.relpath(path, GAME).replace("\\", "/")


def disk(path: str) -> str:
    return os.path.join(GAME, *path.removeprefix("res://").split("/"))


def text(path: str) -> str:
    with open(path, encoding="utf-8") as f:
        return f.read()


def write(path: str, content: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(content)


def own_file(glb: str, picture: Picture) -> str:
    """Where Godot puts a picture it takes out of a GLB."""
    return f"{glb[:-4]}_{picture.name}"


def mapped(glb: str) -> dict[str, str]:
    """The materials a GLB's .import already maps to a .tres."""
    return dict(re.findall(r'^"([^"]+)": \{\n(?:"use_external/.*\n)*?"use_external/path": "([^"]+)"', text(glb + ".import"), re.M))


def keeps_pictures(glb: str) -> bool:
    return "gltf/embedded_image_handling=1" in text(glb + ".import")


def map_materials(glb: str, paths: dict[str, str]) -> None:
    """Maps materials to .tres files in the GLB's .import, and leaves the pictures inside it alone."""
    entries = ",\n".join(f'"{name}": {{\n"use_external/enabled": true,\n"use_external/fallback_path": "{path}",\n'
                         f'"use_external/path": "{path}"\n}}' for name, path in sorted({**mapped(glb), **paths}.items()))
    t = text(glb + ".import")
    t, n = re.subn(r"^_subresources=\{.*?\}$(?=\n[a-z])", lambda _: f'_subresources={{\n"materials": {{\n{entries}\n}}\n}}', t, count=1, flags=re.M | re.S)
    if n != 1:
        raise SystemExit(f"{glb}.import: no _subresources to write to")
    write(glb + ".import", t.replace("gltf/embedded_image_handling=1", "gltf/embedded_image_handling=0"))


def write_material(path: str, m: Material, where: dict[str, str]) -> None:
    files = list(dict.fromkeys(where[p.key] for p in m.slots.values()))
    lines = [f'[gd_resource type="StandardMaterial3D" load_steps={len(files) + 1} format=3]', ""]
    lines += [f'[ext_resource type="Texture2D" path="{f}" id="{i}"]' for i, f in enumerate(files, 1)]
    lines += ["", "[resource]", f'resource_name = "{m.name}"']
    lines += [f'{x} = ExtResource("{files.index(where[m.slots[x].key]) + 1}")' if x in m.slots else x for x in m.lines]
    write(path, "\n".join(lines) + "\n")


def share_picture(own: str, shared: str) -> None:
    """Moves a prop's picture to the shared folder, with its uid and import settings."""
    os.makedirs(TEXTURES, exist_ok=True)
    os.replace(own, shared)
    t = text(own + ".import")
    os.remove(own + ".import")
    uid = re.search(r'^uid="[^"]+"$', t, re.M)
    write(shared + ".import", "\n".join(["[remap]", "", 'importer="texture"', 'type="CompressedTexture2D"', *([uid[0]] if uid else []), "", ""])
          + t[t.index("[params]"):])


def settled_pictures() -> dict[str, str]:
    """The pictures that props already converted keep for themselves: a new prop may be the second to use one."""
    pictures = {}
    for g in glob.glob(os.path.join(PROPS, "*", "*.glb")):
        if os.path.isfile(g + ".import") and not keeps_pictures(g):
            for f in glob.glob(glob.escape(g[:-4]) + "_*"):
                if f.endswith(tuple(SUFFIX.values())):
                    with open(f, "rb") as file:
                        pictures[hashlib.sha256(file.read()).hexdigest()] = f
    return pictures


# ------------------------------------------------------------------ the two jobs
def share() -> None:
    props = {g: read(g) for g in sorted(glob.glob(os.path.join(PROPS, "*", "*.glb"))) if os.path.isfile(g + ".import") and keeps_pictures(g)}
    shared = {hashlib.sha256(open(f, "rb").read()).hexdigest(): f for f in glob.glob(os.path.join(TEXTURES, "*.*")) if not f.endswith(".import")}
    users = collections.defaultdict(set)
    for g, materials in props.items():
        for m in materials:
            for p in m.slots.values():
                users[p.key].add(g)

    settled = settled_pictures()
    moved = {}  # the props' own copies, and where their picture is now
    for g, materials in props.items():
        for p in {p.key: p for m in materials for p in m.slots.values()}.values():
            if len(users[p.key]) < 2 and p.key not in shared and p.key not in settled:
                continue
            own = own_file(g, p)
            if p.key not in shared:
                target = os.path.join(TEXTURES, p.name)
                if os.path.exists(target):
                    raise SystemExit(f"{res(target)} is another picture than the one in {res(g)}: rename one of them")
                first = settled.get(p.key, own)
                share_picture(first, target)
                shared[p.key] = target
                moved[res(first)] = res(target)
            for f in (own, own + ".import"):
                if os.path.isfile(f):
                    os.remove(f)
            moved[res(own)] = res(shared[p.key])

    converted = {g: materials for g, materials in props.items() if any(p.key in shared for m in materials for p in m.slots.values())}
    owners = collections.defaultdict(set)
    for g, materials in converted.items():
        for m in materials:
            if m.name not in mapped(g):
                owners[m.key].add(g)
    library = {}
    for g, materials in converted.items():
        paths = {}
        for m in materials:
            if m.name in mapped(g):
                continue
            path = library.get(m.key)
            if path is None:
                where = {p.key: res(shared.get(p.key) or own_file(g, p)) for p in m.slots.values()}
                common = os.path.join(MATERIALS, m.name + ".tres")
                everywhere = all(p.key in shared for p in m.slots.values())
                if len(owners[m.key]) > 1 or (everywhere and same_material(common, m, where)):
                    path = common
                    if os.path.exists(path) and not same_material(path, m, where):
                        raise SystemExit(f"{res(path)} is another material than {m.name} in {res(g)}: rename one of them")
                else:
                    path = os.path.join(os.path.dirname(g), m.name + ".tres")
                write_material(path, m, where)
                library[m.key] = path if len(owners[m.key]) > 1 else None
            paths[m.name] = res(path)
        map_materials(g, paths)

    for pattern in ("**/*.tres", "**/*.tscn"):
        for f in glob.glob(os.path.join(GAME, pattern), recursive=True):
            t = new = text(f)
            for old, now in moved.items():
                new = new.replace(f'"{old}"', f'"{now}"')
            if new != t:
                write(f, new)
    print(f"{len(moved)} pictures of {len(converted)} props are {len(set(moved.values()))} shared ones now")


def same_material(path: str, m: Material, where: dict[str, str]) -> bool:
    if not os.path.isfile(path):
        return False
    probe = path + ".new"
    write_material(probe, m, where)
    same = text(probe) == text(path)
    os.remove(probe)
    return same


def refresh(glb: str) -> None:
    """Carries the pictures of a GLB that was just exported to the files its materials use."""
    if not os.path.isfile(glb + ".import") or keeps_pictures(glb):
        return
    paths = mapped(glb)
    for m in read(glb):
        if m.name not in paths:
            for p in m.slots.values():
                with open(own_file(glb, p), "wb") as f:
                    f.write(p.data)
            path = os.path.join(os.path.dirname(glb), m.name + ".tres")
            write_material(path, m, {p.key: res(own_file(glb, p)) for p in m.slots.values()})
            map_materials(glb, {m.name: res(path)})
            print(f"  {m.name} is new: wrote {res(path)}")
            continue
        t = text(disk(paths[m.name]))
        files = dict(re.findall(r'^\[ext_resource type="Texture2D".* path="([^"]+)" id="([^"]+)"\]$', t, re.M))
        files = {i: f for f, i in files.items()}
        for slot, p in m.slots.items():
            use = re.search(rf'^{slot} = ExtResource\("([^"]+)"\)$', t, re.M)
            if use is None:
                continue
            file = disk(files[use[1]])
            with open(file, "rb") as f:
                if f.read() == p.data:
                    continue
            with open(file, "wb") as f:
                f.write(p.data)
            print(f"  {res(file)} is painted anew")


if __name__ == "__main__":
    share()
