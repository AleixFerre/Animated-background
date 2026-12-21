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
from pieces import PIECES, FACING_CAMERA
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
    # El importador de glTF crea una malla (Icosphere) para dibujar los huesos: no es parte del modelo. Si se queda,
    # puede acabar siendo la malla activa del join y entonces la media vuelta no se aplica al modelo.
    shapes = {b.custom_shape for o in bpy.data.objects if o.type == 'ARMATURE' for b in o.pose.bones if b.custom_shape}
    for shape in shapes:
        bpy.data.objects.remove(shape, do_unlink=True)
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    # Algunos GLB (los de Kenney) traen la misma malla dos veces, una encima de la otra: solo se queda una.
    def footprint(o):
        return frozenset((tuple(round(c, 4) for c in o.matrix_world @ p.center),
                          o.data.materials[p.material_index].name if o.data.materials else "") for p in o.data.polygons)
    seen = set()
    for obj in list(meshes):
        key = footprint(obj)
        if key in seen:
            meshes.remove(obj)
            bpy.data.objects.remove(obj, do_unlink=True)
        seen.add(key)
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
    # miniaturas (los de FACING_CAMERA ya miran hacia -Z). Con la transformación (y no moviendo vértices) también
    # giran las normales.
    obj.rotation_mode = "XYZ"  # el importador de glTF los deja en cuaternión y entonces rotation_euler no cuenta
    obj.rotation_euler = (0.0, 0.0, 0.0 if item["piece"] in FACING_CAMERA else math.pi)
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
    # Color por vértice × color o textura del material (lo que hace el importador con COLOR_0). El exportador de FBX
    # solo entiende una textura conectada directamente al Base Color (y al Alpha): con el nodo Mix en medio se
    # perdería la textura. Así que el material se queda con su color o su textura, directos y sin el color por vértice
    # (en estos modelos es un degradado gris para el viento y la oclusión de sus shaders, no su color).
    for mat in bpy.data.materials:
        if not mat.node_tree:
            continue
        links = mat.node_tree.links
        for bsdf in [n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED']:
            base = bsdf.inputs['Base Color']
            if base.is_linked and base.links[0].from_node.type == 'MIX':
                mix = base.links[0].from_node
                images = [i.links[0].from_node for i in mix.inputs
                          if i.type == 'RGBA' and i.enabled and i.is_linked and i.links[0].from_node.type == 'TEX_IMAGE']
                colors = [i for i in mix.inputs if i.type == 'RGBA' and i.enabled and not i.is_linked]
                if images:
                    links.new(images[0].outputs['Color'], base)
                elif colors:
                    base.default_value = colors[-1].default_value
                    links.remove(base.links[0])
            # Alpha = alfa de la textura × alfa por vértice (hojas, flores): solo el de la textura. En Unity, un
            # material con textura de alfa se recorta (SceneEditorArtMaterials).
            alpha = bsdf.inputs['Alpha']
            if alpha.is_linked and alpha.links[0].from_node.type == 'MATH':
                images = [i.links[0].from_node for i in alpha.links[0].from_node.inputs
                          if i.is_linked and i.links[0].from_node.type == 'TEX_IMAGE']
                if images:
                    links.new(images[0].outputs['Alpha'], alpha)

    # Cristal de las ventanas: en el GLB es un gris claro opaco, y en Unity las ventanas parecían paneles blancos. Se
    # deja azulado y translúcido: con alfa < 1 el FBX lleva Opacity < 1 y el importador de URP lo hace transparente.
    # Solo en las ventanas (build/window*): en un coche se vería su interior vacío.
    for mat in bpy.data.materials:
        if not item["piece"].startswith("build/window") or mat.name.split(".")[0].lower() != "glass" or not mat.node_tree:
            continue
        for bsdf in [n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED']:
            bsdf.inputs['Base Color'].default_value = (0.55, 0.72, 0.85, 1.0)
            bsdf.inputs['Alpha'].default_value = 0.35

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
    # list(): al renombrar, la colección se reordena y el bucle volvería a pasar por el mismo material.
    for mat in list(bpy.data.materials):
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
