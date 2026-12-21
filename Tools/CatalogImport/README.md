# Importar piezas al catálogo del editor

Las piezas del catálogo que no salen de los fondos son modelos **CC0 de Quaternius** (y la TV, de Kenney) descargados de
[Poly Pizza](https://poly.pizza), todos del mismo estilo low-poly. Aquí no se modela nada: solo se convierten y se
escalan a su tamaño real.

- `pieces.py`: la lista. Por pieza, su id (que no cambia nunca), el modelo de Poly Pizza, los nombres en inglés,
  español, portugués y chino, y su tamaño real (`"h"` metros de alto, `"w"` metros de lado más largo). También los
  nombres de las categorías nuevas.
- `download.py <carpeta>`: baja el GLB de cada pieza (despacio: Poly Pizza corta si se le piden muchas seguidas).
- `convert.py`: en Blender, siempre headless, pasa cada GLB a `Assets/SceneEditor/Art/<Categoría>/<Nombre>.fbx`:
  esqueletos en reposo y sin animación, una sola malla, base en el origen y media vuelta para que mire a la cámara
  (los GLB miran hacia +Z, que en Unity es de espaldas al editor; los de `FACING_CAMERA` ya miran hacia -Z). No cambia la forma.
- `emit.py`: escribe las piezas en `SceneEditorSceneBuilder.cs` y sus textos en `SceneEditorStrings.cs` (entre las
  marcas `BEGIN/END Tools/CatalogImport`) y los créditos en `Assets/SceneEditor/Art/CREDITS.md` y `CREDITS.md`.

Para añadir piezas: añadirlas a `pieces.py` (ids nuevos; los que hay no se cambian ni se quitan), y luego

```sh
python Tools/CatalogImport/download.py Temp/CatalogImport
"S:/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python Tools/CatalogImport/convert.py -- Temp/CatalogImport Assets/SceneEditor/Art
python Tools/CatalogImport/emit.py
```

y en Unity **Tools › Animated Background › Build Scene Editor Scene** (que también añade los textos a la tabla UI).
