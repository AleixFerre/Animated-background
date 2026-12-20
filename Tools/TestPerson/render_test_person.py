"""Renders Assets/Shared/Editor/TestPerson.png: a realistic person framed like a webcam, on pure
green, the way NVIDIA Broadcast delivers it with a green background image. It lets the Editor test
the cut-out and lighting without the real camera.

The person is built from MakeHuman's CC0 assets (base mesh, targets, skin, hair, eyebrows,
eyelashes, eyes and clothes) read straight from their files; no add-on is needed. See README.md.

Usage (headless):
  blender -b --factory-startup --python render_test_person.py -- <assets dir> <output.png>
"""
import gzip
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

ASSETS, OUTPUT = sys.argv[sys.argv.index("--") + 1:][:2]
W, H = 1920, 1080
GREEN = np.array([0.0, 1.0, 0.0])

BODY_TARGETS = [  # (target, weight): a young adult man, MakeHuman's macro modifiers at their defaults
    ("data/targets/macrodetails/universal-male-young-averagemuscle-averageweight.target.gz", 1.0),
    ("data/targets/macrodetails/caucasian-male-young.target.gz", 1.0),
]
PROXIES = [  # (mhclo, material textures)
    ("clothes/male_casualsuit04/male_casualsuit04.mhclo", "clothes"),
    ("hair/short02/short02.mhclo", "hair"),
    ("eyebrows/eyebrow001/eyebrow001.mhclo", "cards"),
    ("eyelashes/eyelashes01/eyelashes01.mhclo", "cards"),
    ("eyes/high-poly/high-poly.mhclo", "eyes"),
]


def asset(path):
    return os.path.join(ASSETS, path)


def read_obj(path, group=None):
    """Vertices, UVs and faces (as (vertex, uv) index lists) of an OBJ; optionally one group."""
    verts, uvs, faces = [], [], []
    current = None
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            parts = line.split()
            if not parts:
                continue
            if parts[0] == "v":
                verts.append([float(x) for x in parts[1:4]])
            elif parts[0] == "vt":
                uvs.append([float(x) for x in parts[1:3]])
            elif parts[0] == "g":
                current = parts[1] if len(parts) > 1 else None
            elif parts[0] == "f" and (group is None or current == group):
                face = []
                for p in parts[1:]:
                    idx = p.split("/")
                    face.append((int(idx[0]) - 1, int(idx[1]) - 1 if len(idx) > 1 and idx[1] else -1))
                faces.append(face)
    return np.array(verts, np.float64), np.array(uvs, np.float64), faces


def group_vertices(path, name):
    """Indices of the vertices of one group of an OBJ (MakeHuman's joint markers)."""
    found, current = set(), None
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            if line.startswith("g "):
                current = line.split()[1]
            elif line.startswith("f ") and current == name:
                found.update(int(p.split("/")[0]) - 1 for p in line.split()[1:])
    return sorted(found)


def lower_arms(coords, obj_path, degrees):
    """Brings the arms down from MakeHuman's A pose, turning them about each shoulder joint.
    The clothes are fitted afterwards, so the sleeves follow."""
    for side, sign in (("l", 1.0), ("r", -1.0)):
        pivot = coords[group_vertices(obj_path, f"joint-{side}-shoulder")].mean(axis=0)
        x = (coords[:, 0] - pivot[0]) * sign
        below = pivot[1] - coords[:, 1]
        # Out from the shoulder along the arm, and nothing above the shoulder (the head).
        t = np.clip((x - 0.35 * below + 0.4) / 1.1, 0, 1) * np.clip((below + 0.3) / 0.6, 0, 1)
        angle = -math.radians(degrees) * sign * t * t * (3 - 2 * t)
        dx, dy = coords[:, 0] - pivot[0], coords[:, 1] - pivot[1]
        coords[:, 0] = pivot[0] + dx * np.cos(angle) - dy * np.sin(angle)
        coords[:, 1] = pivot[1] + dx * np.sin(angle) + dy * np.cos(angle)


def apply_target(coords, path, weight):
    with gzip.open(path, "rt") as f:
        for line in f:
            parts = line.split()
            if len(parts) == 4 and not line.startswith("#"):
                coords[int(parts[0])] += weight * np.array([float(x) for x in parts[1:]])


def read_mhclo(path):
    """Fitting data of a MakeHuman proxy: per vertex references, weights and offsets."""
    info = {"refs": [], "delete": set(), "scale": {}}
    section = None
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            parts = line.split()
            if not parts or parts[0].startswith("#"):
                continue
            key = parts[0]
            if key in ("x_scale", "y_scale", "z_scale"):
                info["scale"]["xyz".index(key[0])] = (int(parts[1]), int(parts[2]), float(parts[3]))
            elif key == "obj_file":
                info["obj"] = parts[1]
            elif key == "material":
                info["material"] = parts[1]
            elif key == "verts":
                section = "verts"
            elif key == "delete_verts":
                section = "delete"
            elif key[0].isalpha():
                section = None
            elif section == "verts":
                if len(parts) == 1:
                    info["refs"].append(((int(parts[0]),) * 3, (1.0, 0.0, 0.0), (0.0, 0.0, 0.0)))
                else:
                    info["refs"].append((tuple(int(x) for x in parts[:3]),
                                         tuple(float(x) for x in parts[3:6]),
                                         tuple(float(x) for x in parts[6:9])))
            elif section == "delete":
                i = 0
                while i < len(parts):
                    if i + 2 < len(parts) and parts[i + 1] == "-":
                        info["delete"].update(range(int(parts[i]), int(parts[i + 2]) + 1))
                        i += 3
                    else:
                        info["delete"].add(int(parts[i]))
                        i += 1
    return info


def fit(info, base):
    scale = np.ones(3)
    for axis, (a, b, den) in info["scale"].items():
        scale[axis] = abs(base[a][axis] - base[b][axis]) / den
    out = np.empty((len(info["refs"]), 3))
    for i, (idx, w, off) in enumerate(info["refs"]):
        out[i] = w[0] * base[idx[0]] + w[1] * base[idx[1]] + w[2] * base[idx[2]] + np.array(off) * scale
    return out


def to_blender(coords):
    # MakeHuman: decimetres, +Y up, facing +Z. Blender: metres, +Z up; the person faces -Y.
    return np.stack([coords[:, 0], -coords[:, 2], coords[:, 1]], axis=1) * 0.1


def build_mesh(name, coords, uvs, faces, material):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in to_blender(coords)], [], [[v for v, _ in f] for f in faces])
    if len(uvs):
        layer = mesh.uv_layers.new(name="UVMap")
        loop_uvs = [uvs[t] if t >= 0 else (0.0, 0.0) for f in faces for _, t in f]
        layer.data.foreach_set("uv", np.array(loop_uvs, np.float32).ravel())
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def image_node(nodes, path, colour=True):
    node = nodes.new("ShaderNodeTexImage")
    node.image = bpy.data.images.load(path)
    if not colour:
        node.image.colorspace_settings.name = "Non-Color"
    return node


def material(name, folder, mhmat, kind):
    """Principled material from the textures named in a .mhmat."""
    textures = {}
    with open(os.path.join(folder, mhmat), encoding="utf-8", errors="replace") as f:
        for line in f:
            parts = line.split()
            if len(parts) == 2 and parts[0] in ("diffuseTexture", "normalmapTexture"):
                textures[parts[0]] = os.path.normpath(os.path.join(folder, os.path.dirname(mhmat), parts[1]))
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = nodes["Principled BSDF"]
    if "diffuseTexture" in textures:
        tex = image_node(nodes, textures["diffuseTexture"])
        links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if kind in ("hair", "cards", "eyes"):
            links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    if "normalmapTexture" in textures:
        tex = image_node(nodes, textures["normalmapTexture"], colour=False)
        normal = nodes.new("ShaderNodeNormalMap")
        links.new(tex.outputs["Color"], normal.inputs["Color"])
        links.new(normal.outputs["Normal"], bsdf.inputs["Normal"])
    bsdf.inputs["Roughness"].default_value = {"skin": 0.5, "hair": 0.7, "cards": 0.6, "eyes": 0.05,
                                              "clothes": 0.85}[kind]
    if kind == "skin":
        bsdf.inputs["Subsurface Weight"].default_value = 0.2
        bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
        bsdf.inputs["Subsurface Scale"].default_value = 0.004
    return mat


def area_light(name, location, target, size, power, colour):
    light = bpy.data.lights.new(name, "AREA")
    light.shape, light.size, light.energy, light.color = "DISK", size, power, colour
    obj = bpy.data.objects.new(name, light)
    obj.location = location
    obj.rotation_euler = (Vector(target) - Vector(location)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(obj)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene

    base, base_uvs, body_faces = read_obj(asset("data/3dobjs/base.obj"), group="body")
    for path, weight in BODY_TARGETS:
        apply_target(base, asset(path), weight)
    lower_arms(base, asset("data/3dobjs/base.obj"), 32)

    deleted = set()
    for mhclo, kind in PROXIES:
        info = read_mhclo(asset(mhclo))
        deleted |= info["delete"]
        folder = os.path.dirname(asset(mhclo))
        coords = fit(info, base)
        _, uvs, faces = read_obj(os.path.join(folder, info["obj"]))
        mhmat = info.get("material") or os.path.splitext(info["obj"])[0] + ".mhmat"
        if kind == "eyes":
            mhmat = "../materials/brown.mhmat"
        build_mesh(os.path.basename(folder), coords, uvs, faces,
                   material(os.path.basename(folder), folder, mhmat, kind))

    skin_folder = asset("skins/young_caucasian_male")
    body_faces = [f for f in body_faces if not any(v in deleted for v, _ in f)]
    body = build_mesh("body", base, base_uvs, body_faces,
                      material("skin", skin_folder, "young_caucasian_male.mhmat", "skin"))
    body.modifiers.new("smooth", "SUBSURF").levels = 1
    body.modifiers["smooth"].render_levels = 1

    # Webcam framing: on the desk, a little below the eyes, head in the upper middle.
    head = to_blender(base)[np.array(sorted({v for f in body_faces for v, _ in f}))]
    top = head[:, 2].max()
    eyes = Vector((0.0, 0.0, top - 0.115))
    cam_data = bpy.data.cameras.new("webcam")
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.angle = math.radians(72)
    cam = bpy.data.objects.new("webcam", cam_data)
    cam.location = eyes + Vector((0.0, -0.78, -0.04))
    cam.rotation_euler = (eyes + Vector((0.0, 0.0, -0.15)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam

    # A room: soft window light front-left, the monitor in front (cool), a little from behind.
    area_light("window", eyes + Vector((-0.9, -0.8, 0.5)), eyes, 1.2, 22, (1.0, 0.95, 0.88))
    area_light("monitor", eyes + Vector((0.05, -0.55, -0.1)), eyes, 0.5, 3, (0.85, 0.9, 1.0))
    area_light("back", eyes + Vector((0.6, 0.8, 0.6)), eyes, 0.8, 10, (1.0, 0.92, 0.85))
    world = bpy.data.worlds.new("room")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.33, 0.3, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.25
    scene.world = world

    scene.render.engine = "CYCLES"
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = "OPTIX"
        prefs.get_devices()
        for device in prefs.devices:
            device.use = True
        scene.cycles.device = "GPU"
    except Exception as error:  # no GPU: CPU is just slower
        print("CPU render:", error)
    scene.cycles.samples = 256
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = W, H
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    raw = os.path.splitext(OUTPUT)[0] + "_rgba.png"
    scene.render.filepath = raw
    bpy.ops.render.render(write_still=True)

    # Over pure green like NVIDIA Broadcast, with a little sensor noise.
    img = bpy.data.images.load(raw)
    px = np.array(img.pixels[:], np.float32).reshape(H, W, 4)[::-1]
    rgb, a = px[..., :3], px[..., 3:4]
    out = rgb * a + GREEN * (1 - a)
    out += np.random.default_rng(1).normal(0, 1.2 / 255, out.shape) * a
    out = np.clip(out, 0, 1)
    final = bpy.data.images.new("TestPerson", W, H)
    final.pixels[:] = np.concatenate([out, np.ones((H, W, 1), np.float32)], axis=2)[::-1].ravel()
    final.filepath_raw = OUTPUT
    final.file_format = "PNG"
    final.save()
    os.remove(raw)
    print("saved", OUTPUT)


main()
