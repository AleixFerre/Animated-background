# Generador de islas flotantes (Blender)

Genera los FBX de `Assets/FloatingIslands/Art/Islands/` (`Island_Big`, `Island_Right`, `Island_Top`, `IslandDebris`).
Las islas son 100 % procedurales: no parten de ningún modelo de terceros.

```bash
"S:/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python Tools/FloatingIslandsKit/kit.py -- <carpeta_fbx> <carpeta_previews> [Island_Big Island_Right Island_Top IslandDebris]
```

Usa rutas absolutas en las dos carpetas. Sin nombres genera las cuatro. Después copia los `.fbx` a
`Assets/FloatingIslands/Art/Islands/` (conservando los `.meta`) y regenera la escena con
**Tools › Animated Background › Build Floating Islands Scene**. Ejecútalo siempre headless (`-b`): en un Blender abierto
la interfaz se queda colgada mientras dura.

| Archivo | Qué hace |
|---|---|
| `kit.py` | Construcción: losas de hierba con borde redondeado que sobresale, núcleos ocultos, columnas de roca convexas biseladas apiladas en estratos alrededor de cada nivel, base invertida que se estrecha hasta una punta, cauces y pozas recortados con booleanas exactas, agua, piedras, y pintura por vértice (tonos por bloque, manchas, estratos, AO por rayos). |
| `kit_designs.py` | Diseño de cada isla: contorno, niveles, arroyos, pozas, árboles y cámaras de preview. |
| `sdf.py`, `island.py` | Utilidades: ruido, polilíneas y contornos (`Outline`). |

Contrato con `Editor/FloatingIslandsSceneBuilder.cs`: objetos `Rock`, `Grass`, `Stones`, `Water` con materiales del
mismo nombre (el builder los reasigna); colores de vértice sRGB con AO en alfa; empties `Lip_<nombre>_L/R/F` (labio
de cada cascada), `<nombre>_Base`, `TreeSpot_i` (escala = tamaño del pino) y `BushSpot_i`. `IslandDebris.fbx` trae
`Debris_0..2`.

Cuidado con el agua: dos láminas opacas que se solapan no pueden estar a la misma altura (ni a 1 cm). A 70–120 m de la
cámara se pelean en el buffer de profundidad y parpadean cuando la isla se mece. Por eso cada arroyo sale de su poza
`DROP` (7 cm) por debajo de la superficie de esta (`kit_designs.py`); la poza tapa el escalón.

Lo mismo con los cortes de cauces y pozas: cada sólido se recorta con su propio cortador, un poco mayor según el tipo
(losa de hierba exacto, columnas de roca +5–17 cm alternando, núcleos ocultos +25 cm). Con un solo cortador las paredes
de sólidos solapados quedaban coplanarias y parpadeaban. Por eso el labio de cada cascada se busca con un rayo 35 cm por
debajo del lecho, por debajo del corte más hondo. Los niveles bajos se limitan a donde se ven: si un nivel se extiende
bajo otro más alto, su borde de hierba asoma como hojas verdes en medio del acantilado.

El agua de un río que acaba en cascada se para 0,3 m antes del borde y su sobreancho bajo las orillas se estrecha en el
último 1,2 m: así queda tapada por el primer metro de la cinta de la cascada (que genera Unity) y no asoma una losa
blanca plana sobre el vacío.
