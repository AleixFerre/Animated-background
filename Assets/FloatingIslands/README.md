# Islas flotantes al atardecer

Escena: `Assets/Scenes/FloatingIslands.unity`. Se regenera desde **Tools › Animated Background › Build Floating Islands Scene**
(`Editor/FloatingIslandsSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con los scripts que deben sobrevivir a cambios de modelo, y dentro
un hijo `Model` con el asset real (instancia del FBX de `Art/`) o, si todavía es procedural, un hijo `Placeholder` hecho
de primitivas. Los modelos reales están en `Art/` (créditos y licencias en `Art/CREDITS.md`); el builder importa cada FBX
con *Bake Axis Conversion* y le reasigna por nombre los materiales URP de `Materials/` (`M_*`), así todos comparten la
paleta pastel de la escena sin importar los colores con los que venían. Lo que sigue siendo procedural lleva el prefijo
`PH_` y está en `Placeholders/` (texturas pintadas por código en el builder: degradado del cielo, sol, nubes, vetas de agua).
Las mallas de las cascadas también las genera el builder y las guarda en `Meshes/`.

La cámara está en el origen mirando a +z sin inclinación y **no se mueve** (la imagen de la persona va encima); el builder coloca todo con `ScreenPoint(sx, sy, distancia)`
(fracciones de pantalla), así que para mover algo en el encuadre basta con cambiar esas fracciones.

| Slot (jerarquía) | Contenido actual | Notas |
|---|---|---|
| `Sky/SkyDome` | Procedural: esfera de 2000 m con `PH_SkyGradient` (#7db4ec → #d9c6d8 → #f8c9a6) | Se queda así: un degradado pintado encaja mejor que cualquier HDRI. El encuadre solo ve v 0.39–0.61. |
| `Sky/Sun` | Procedural: dos quads aditivos, disco `PH_Sun` (HDR, hace bloom) y halo `PH_SunHalo` | La luz que ilumina las islas es `Rendering/Sunlight`, aparte. |
| `Sky/Whale` | **`Art/Animals/Whale.fbx`** (ballena jorobada low-poly de Quaternius, CC0, con su esqueleto en reposo) con `M_Whale` (Lit transparente, #5a74a0 al 35 %) | `IslandsWhaleGlide` la hace nadar por código, todo colgado de una sola fase de brazada: la fase avanza con la distancia recorrida (una brazada cada 14 m, ~7 s a 2 m/s), una onda recorre la columna (`Spine2..4`, `Tail`) creciendo hacia la aleta caudal, la velocidad da un empujón tras cada barrido de la cola, el cuerpo sube y cabecea a contrafase de la cola y se ladea un poco; las aletas pectorales apenas se mueven unos grados, con retraso. También la funde en los extremos escribiendo `_BaseColor`. El builder la orienta con la nariz hacia +x midiendo sus huesos `Head` y `Tail` y le pasa los huesos. |
| `Sky/Birds/Gull_*` | **`Art/Animals/Seagull.fbx`** ×4 (gaviota de Poly by Google, CC-BY) con `M_Gull` | El FBX trae cada ala partida en dos: `Wing_A/B` (pivote en el hombro) y `Tip_A/B` (pivote en la muñeca; el builder las cuelga del ala interior). `IslandsBirdFlight` mueve cada gaviota por su cuenta a lo largo de una curva: mira hacia donde vuela, se inclina en los giros, bate con su propio ritmo y fase (la punta va con retraso respecto al hombro) y de vez en cuando planea con las alas en M. |
| `Clouds/Cloud_*` | Procedural: quads con `PH_CloudWide` / `PH_CloudPuffy` / `PH_CloudNear` | Se quedan como sprites suaves: las nubes low-poly desentonaban con el cielo pintado. `IslandsCloudDrift` las desplaza. |
| `Islands/Island_Big` | **`Art/Islands/Island_Big.fbx`**, isla propia generada en Blender con `Tools/FloatingIslandsKit` (ver su README) con `M_IslandRock`, `M_IslandGrass`, `M_IslandStone` y `M_IslandWater` | Inclinada 22° hacia cámara. Tres niveles de hierba sobre acantilados de bloques de roca naranja en estratos y una base que se estrecha hasta una punta. Un manantial en la meseta alta baja en arroyo, cae en una cascada pequeña a una poza, sigue en río por el nivel principal y sale por el borde delantero en la cascada grande. Roca y hierba van pintadas por vértice (tonos por bloque, manchas, AO) con `Shaders/PaintedTerrain` (luz en rampa, recibe y proyecta sombras); el agua es `Shaders/StylizedWater`. |
| `Islands/Island_Right` | **`Art/Islands/Island_Right.fbx`** (mismo generador) | Dos niveles; una poza en la meseta da un río que cae por el borde delantero derecho con su cascada (más corta y con menos niebla: encima del sol se quemaba a blanco). |
| `Islands/Island_Top` | **`Art/Islands/Island_Top.fbx`** (mismo generador) | Isla pequeña de un nivel, solo con pinos. |
| `Islands/*/Model/Trees` | Pinos **`Art/Trees/Pine_1..3`** y arbustos **`Bush_Round`, `Bush_Flowers`** (Stylized Nature MegaKit de Quaternius, CC0) con `M_TreeWood` (corteza con normal map), `M_PineLeaves`, `M_TreeLeavesLight/Dark` y `M_Flowers` | Cada uno se coloca en un empty `TreeSpot_i` / `BushSpot_i` del FBX (puestos en Blender sobre la hierba, lejos del agua; la escala del empty es el tamaño), con su giro. Proyectan sombra sobre la hierba. |
| `Islands/Island_Big/Debris`, `Island_Right/Debris` | Piezas `Debris_0..2` de **`Art/Islands/IslandDebris.fbx`** (mismo generador) | Rocas sueltas con su trozo de hierba alrededor de las islas, cada una con su propio `IslandBob`. |
| `Islands/*/Model/Waterfall_<labio>` | Procedural: cinta `Meshes/Waterfall_<labio>_<isla>.asset` con `Materials/M_Waterfall` + partículas `Mist` (`PH_Mist`); las cascadas pequeñas, además, `Splash_<labio>` (`PH_Splash`) en su poza | Definitivo. Una cascada por cada trío de empties `Lip_<labio>_L/R/F` del FBX (los dos lados del cauce en el labio y un punto aguas abajo). Una sola malla continua: empieza 1 m arroyo arriba, tumbada sobre el agua (aparece con alfa de vértice), se curva sobre el labio y cae con el mismo ancho que el arroyo (solo un 4 % más estrecha abajo: si se abre parece una cola de caballo). La grande (`Big`) gira para verse de frente y en su último 45 % se va aclarando y adelgazando en rocío (primero el cuerpo, las vetas blancas un poco después); las pequeñas caen hasta el empty `<labio>_Base` de su poza. |

## Aspecto de las cascadas

Estilo pintado, como en las referencias de islas flotantes: bandas planas (laterales más saturados, cuerpo aguamarina,
centro más claro con bordes ondulados) cruzadas por vetas blancas nítidas que bajan en trazos largos, una banda de
espuma blanca en el labio con el borde inferior redondeado y roto, y un final en el que la lámina se aclara y se
adelgaza en rocío, sin agujeros ni un corte brusco. Todo en `Shaders/Waterfall.shader`; los colores se ajustan en
`WaterfallMaterial` del builder.

## Lo que ya es definitivo

- `Shaders/Waterfall.shader` + `Materials/M_Waterfall.mat`: el agua baja por `_Time`; la cinta trae en uv2.x la espuma
  del labio y en uv2.y cuánto ha avanzado el final, y en el alfa de vértice su aparición sobre el arroyo. No necesita script.
- `Shaders/PaintedTerrain.shader`: color de vértice con luz en rampa, sombras del sol (`_ShadowStrength`) y pase
  ShadowCaster. `Scripts/SceneShadowSettings.cs`, solo mientras la escena está activa (lo
  devuelve todo al salir), ajusta las sombras del sol para islas a 70–125 m: distancia 150 m, una sola cascada de
  4096 px (con las cuatro del proyecto, las dos primeras cubrían el cielo vacío y las islas se quedaban con 1024 px) y
  más bias. Sin eso salía *shadow acne*: rayas oscuras punteadas en la roca y en las orillas que parpadeaban al mecerse
  las islas.
- `Scripts/IslandBob.cs`: cada isla (y cada roca suelta) sube y baja despacio con su propio periodo y fase, con un leve balanceo.
- `Scripts/IslandsCloudDrift.cs`, `Scripts/IslandsBirdFlight.cs` (bandada cada 25–50 s, cada gaviota con su vuelo),
  `Scripts/IslandsWhaleGlide.cs` (nado procedural sincronizado con el avance; una pasada cada ~2 min con fundido en los extremos).
- `Rendering`: cámara fija → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom suave + viñeta ligera, 30 fps
  (sin `CameraDrift`: la cámara no se mueve). El perfil `Settings/FloatingIslandsVolume` pone **Tonemapping = None**: el volumen por defecto del
  pipeline aplica Neutral y apaga los pasteles del cielo. Luz direccional cálida `Sunlight` desde la derecha y desde arriba
  (38°, con sombras) + luz ambiental trilight (sin skybox): las islas tienen un lado iluminado y otro en sombra, y los
  pinos y los niveles altos proyectan sombra sobre la hierba.

## Encuadre

La persona tapa el centro inferior. Ahí solo hay cielo liso que pasa de lila a melocotón; las islas grandes están a los
lados, la pequeña arriba en el centro (por encima de la cabeza) y la ballena y las gaviotas en la franja alta. Todo se
mueve despacio: nubes de 2–3 m/s a cientos de metros, islas ±0,6–0,8 m.
