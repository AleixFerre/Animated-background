"""Convierte los GLB descargados del catálogo (Poly Pizza, CC0) a FBX para Unity.

Uso (siempre headless):
  "S:/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python Tools/CatalogImport/convert.py -- <carpeta_glb> <Assets/SceneEditor/Art> [id ...]

Por cada pieza: importa el GLB, deja los esqueletos en su pose de reposo (sin animación), une todas las
mallas en una, pone la base en el origen (centrada en X e Y, apoyada en Z=0), guarda sus texturas en
<Art>/<Categoría>/Textures, la gira media vuelta para que mire a la cámara (-Z en Unity) y exporta <Art>/<Categoría>/<Nombre>.fbx. No cambia la forma: no se modela nada.
Sin ids, todas las de pieces.py. Escribe <carpeta_glb>/sizes.json con el tamaño de cada pieza (metros: ancho, alto, fondo en ejes de Unity) y sus triángulos.
"""
import bpy, json, math, os, sys

args = sys.argv[sys.argv.index("--") + 1:]
glb_dir, art_dir, only = args[0], args[1], args[2:]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pieces import PIECES
selection = [{"piece": pid} for pid in PIECES if not only or pid in only]


def pascal(text):
    return "".join(w[:1].upper() + w[1:] for w in text.replace("-", " ").split())


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


sizes = {}
for item in selection:
    category, slug = item["piece"].split("/")
    folder = os.path.join(art_dir, pascal(category))
    textures = os.path.join(folder, "Textures")
    os.makedirs(textures, exist_ok=True)
    name = pascal(slug)
    reset()
    bpy.ops.import_scene.gltf(filepath=os.path.join(glb_dir, item["piece"].replace("/", "__") + ".glb"))

    # Esqueletos: la malla se queda en la pose de reposo y el esqueleto se va.
    for obj in list(bpy.data.objects):
        if obj.type == 'ARMATURE':
            obj.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    for obj in meshes:
        for mod in list(obj.modifiers):
            if mod.type == 'ARMATURE':
                bpy.context.view_layer.objects.active = obj
                bpy.ops.object.modifier_apply(modifier=mod.name)
        obj.shape_key_clear() if obj.data.shape_keys else None
    for obj in meshes:
        world = obj.matrix_world.copy()
        obj.parent = None
        obj.matrix_world = world
    for obj in [o for o in bpy.data.objects if o.type != 'MESH']:
        bpy.data.objects.remove(obj, do_unlink=True)

    # Una sola malla, con las transformaciones aplicadas.
    bpy.ops.object.select_all(action='DESELECT')
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Media vuelta: los modelos de glTF miran hacia +Z y en Unity eso es de espaldas a la cámara del editor y de las
    # miniaturas. Con la transformación (y no moviendo vértices) también giran las normales.
    obj.rotation_mode = "XYZ"  # el importador de glTF los deja en cuaternión y entonces rotation_euler no cuenta
    obj.rotation_euler = (0.0, 0.0, math.pi)
    bpy.context.view_layer.update()
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    obj.name = name
    obj.data.name = name

    # Base en el origen.
    xs = [v.co.x for v in obj.data.vertices]; ys = [v.co.y for v in obj.data.vertices]; zs = [v.co.z for v in obj.data.vertices]
    offset = ((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs))
    for v in obj.data.vertices:
        v.co.x -= offset[0]; v.co.y -= offset[1]; v.co.z -= offset[2]
    width, depth, height = max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs)

    # Texturas fuera del FBX, con nombre propio.
    # Color por vértice × color del material (lo que hace el importador con COLOR_0): el FBX solo se llevaría
    # el blanco por defecto, así que el material se queda con su color y sin el nodo.
    for mat in bpy.data.materials:
        if not mat.node_tree:
            continue
        for bsdf in [n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED']:
            base = bsdf.inputs['Base Color']
            if not base.is_linked or base.links[0].from_node.type != 'MIX':
                continue
            mix = base.links[0].from_node
            colors = [i for i in mix.inputs if i.type == 'RGBA' and i.enabled and not i.is_linked]
            if colors:
                base.default_value = colors[-1].default_value
                mat.node_tree.links.remove(base.links[0])

    # Las del GLB vienen empaquetadas: se escriben sus bytes tal cual (PNG o JPEG), sin recomprimir.
    for image in bpy.data.images:
        if not image.packed_file:
            continue
        data = bytes(image.packed_file.data)
        ext = ".jpg" if data[:3] == b"\xff\xd8\xff" else ".png"
        # Con el nombre de la imagen original, compartido si otra pieza ya trae la misma; si se llama igual pero
        # es distinta, con el de la pieza delante.
        file = os.path.join(textures, pascal(image.name.rsplit('.', 1)[0]) + ext)
        if os.path.exists(file) and open(file, "rb").read() != data:
            file = os.path.join(textures, f"{name}_{pascal(image.name.rsplit('.', 1)[0])}{ext}")
        open(file, "wb").write(data)
        image.filepath = file
    for mat in bpy.data.materials:
        mat.name = f"{name}_{mat.name}"

    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    path = os.path.join(folder, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, bake_anim=False, add_leaf_bones=False,
                             bake_space_transform=True, path_mode='RELATIVE', embed_textures=False,
                             colors_type='SRGB', use_triangles=True)
    sizes[item["piece"]] = {"fbx": os.path.relpath(path, art_dir).replace("\\", "/"), "width": round(width, 3),
                            "height": round(height, 3), "depth": round(depth, 3), "tris": tris,
                            "materials": len(obj.data.materials), "textures": len([i for i in bpy.data.images if i.filepath])}
    print("OK", item["piece"], sizes[item["piece"]])

json.dump(sizes, open(os.path.join(glb_dir, "sizes.json"), "w", encoding="utf-8"), indent=1)
print("TOTAL", len(sizes))
