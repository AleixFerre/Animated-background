# Aurora boreal sobre un lago

Escena: `Assets/Scenes/AuroraLake.unity`. Se regenera desde **Tools › Animated Background › Build Aurora Lake Scene**
(`Editor/AuroraLakeSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con un hijo `Model` (instancias de los modelos reales de `Art/`)
o, si todavía es procedural, un hijo `Placeholder` hecho de primitivas. Los scripts que deben sobrevivir a un cambio
de asset van en el slot, nunca dentro de `Model`/`Placeholder`.

- `Art/` — modelos y texturas reales (todos CC0; autores y fuentes en `Art/CREDITS.md`).
- `Materials/` — materiales URP de los assets reales (`M_*`), creados por el builder; el builder también remapea los
  materiales de cada FBX a estos (Model Importer › Materials).
- `Placeholders/` — texturas y materiales procedurales (`PH_*`) de cielo, aurora y estrellas.

| Slot (jerarquía) | Contenido actual | Asset | Notas |
|---|---|---|---|
| `Sky/SkyDome` | Esfera de 2000 m con `PH_SkyGradient` | Procedural (placeholder) | Si pasa a Skybox de Lighting, borrar el slot entero. Opcional: cúpula con vía láctea suave. |
| `Sky/StarField` | Partículas con `PH_Star` (punto suave) | Procedural (definitivo) | Solo cambia el material del `ParticleSystemRenderer`; `StarField` se queda. |
| `Sky/ShootingStar` | Esfera + `TrailRenderer` con `PH_ShootingStar` | Procedural (definitivo) | Cambiar material del trail y de `Head`; `ShootingStar` se queda. |
| `Aurora/Ribbon_Main`, `Ribbon_High`, `Ribbon_Low` | Una cinta continua por banda (`AuroraCurtain`), cuyo pie sigue una curva a varios km por el cielo, con el shader `Shaders/AuroraRibbon.shader` (velo suave, estrías tenues, borde inferior verde y cima violeta) | Procedural (definitivo) | La cúpula del cielo mide 20 km de radio para que las bandas estén a distancias realistas. Las bandas van de lado: una banda que apunta a la cámara se ve de canto y forma una columna. |
| `Landscape/Mountains_Back` | 3 instancias de `Art/Mountains/Terrain005_Massif.fbx` (macizo nevado) con `M_MountainSnow` | ambientCG **Terrain005** (CC0) | Malla generada del heightmap; la base queda bajo el agua. Todas las montañas están delante de la aurora (z < 410). |
| `Landscape/Mountains_Front` | 4 instancias de `Art/Mountains/Terrain004_Ridge.fbx` (sierras oscuras a los lados y orillas cercanas) con `M_MountainForest` | ambientCG **Terrain004** (CC0) | `Bank_Left`/`Bank_Right` son las orillas cercanas donde crecen los abetos grandes. |
| `Landscape/Forest` | ~100 abetos (`Art/Trees/Fir_A/B/C.fbx`) con `M_FirBark` y `M_FirTwig` (alpha clip, doble cara) | Poly Haven **Fir Tree 01**, LOD2 (CC0) | Se colocan con raycast sobre las sierras; ninguno en el centro del encuadre. |
| `Landscape/ShoreRocks` | `Art/Rocks/rock_moss_set_01.fbx` (6 rocas) en las esquinas inferiores, medio hundidas, con `M_ShoreRock` | Poly Haven **Rock Moss Set 01** (CC0) | El centro inferior queda libre para la persona. |
| `Landscape/Lake` | Plano con `M_LakeWater` + `PlanarReflection` | Procedural (definitivo) | Mantener la capa **Water**: el reflejo la excluye. |

## Lo que ya es definitivo

- `Shared/Scripts/PlanarReflection.cs` + `Shared/Shaders/PlanarReflectionWater.shader`: reflejo plano del lago.
- `Scripts/StarField.cs`, `Scripts/ShootingStar.cs`: estrellas con parpadeo y estrella fugaz cada 20–40 s.
- `Scripts/AuroraCurtain.cs`: cortinas de aurora.
- La cámara está quieta a propósito: el recorte de la webcam va encima y cualquier movimiento de cámara rompe la ilusión.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.
  Luces: `Moonlight` (luna baja a la derecha, rasante sobre la nieve) y `AuroraFill` (relleno verde tenue desde la aurora);
  ambiente plano azul oscuro.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay montañas bajas y agua; el movimiento fuerte (aurora,
estrella fugaz) queda arriba y a los lados. Los abetos y las rocas enmarcan por los lados.
