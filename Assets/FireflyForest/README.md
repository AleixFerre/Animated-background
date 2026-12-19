# Bosque de luciérnagas

Escena: `Assets/Scenes/FireflyForest.unity`. Se regenera desde **Tools › Animated Background › Build Firefly Forest Scene**
(`Editor/FireflyForestSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

Un claro de bosque de noche bajo la luna: cielo en degradado, tres capas de pinos con la cámara quieta, bancos de niebla que derivan de lado, sotobosque en los lados del claro y unas 35 luciérnagas
que flotan y parpadean.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con un hijo `Model` que contiene el asset real (instancias de los
FBX de `Art/Models`). Los scripts van en el slot, nunca dentro de `Model`.

- `Art/`: assets descargados (modelos FBX y texturas). Licencias y fuentes en `Art/CREDITS.md` (todo CC0 / dominio
  público).
- `Materials/`: materiales URP Lit (`FF_*`) que crea el builder para los modelos. Los FBX importan con sus materiales
  remapeados a estos, así que también se ven bien si se arrastran a mano a una escena.
- `Generated/`: lo que el builder genera por código (efectos procedurales y la malla del suelo).

Las tres capas de árboles usan los mismos cinco pinos; el builder cambia sus materiales por capa:
`FF_TreesFar_*` (planos, emisión verde azulada = niebla delante), `FF_TreesMid_*` (más oscuros) y `FF_Pine*`
(iluminados por la luna, para los cercanos). La profundidad se lee por valor: lo cercano (pinos y árbol seco de
los bordes, sotobosque) usa los albedos más oscuros y casi sin emisión, así que queda casi en silueta con un borde de
luz de luna; solo las capas media y lejana se aclaran hacia el color de la niebla. Las agujas son de doble cara y la
luna está detrás, así que un tinte claro en `FF_PineLeaves` vuelve pálida toda la copa: mantenerlo oscuro.

| Slot (jerarquía) | Qué contiene ahora | Origen |
|---|---|---|
| `Sky/SkyDome` | Esfera de 2000 m con `Generated/SkyGradient.png` (#0a1824 arriba → #14403f en el horizonte) | Procedural (sigue siendo así: un HDRI nocturno a ≤2K queda borroso en 66° de campo) |
| `Sky/Moon` | Quad aditivo con `Generated/Moon.png`: la cara visible real de la Luna (mapa de color LRO de la NASA proyectado en ortográfica) dentro del halo suave | `Art/Textures/lroc_color_poles_1k.jpg` + halo procedural |
| `Forest/Ground` | Malla de suelo generada (`Generated/ForestGround.asset`: llano en el claro, dos lomas suaves a los lados, ruido leve) con `FF_ForestFloor` | Textura *Forest Leaves 04* (Poly Haven), difusa + normal 1K |
| `Forest/Trees_Far` | ~90 pinos en dos filas a z≈114–144, más bajos en el centro | Pinos Quaternius (`Pine_1..5`), material `FF_TreesFar_*` |
| `Forest/Trees_Mid` | 8 pinos altos a los lados (z≈46–60), el centro despejado | Pinos Quaternius, material `FF_TreesMid_*` |
| `Forest/Trees_Near` | Pino grande en el borde izquierdo y otro detrás, árbol seco cuyas ramas entran por la derecha, pino y abeto joven a la derecha | Pinos y *Dead Tree* de Quaternius, materiales `FF_PineBark`/`FF_PineLeaves`/`FF_DeadTreeBark` |
| `Forest/Undergrowth` | Helechos, arbustos, matas de hierba, setas (con un brillo leve), rocas, un tocón y un tronco caído con musgo, solo en los lados del claro | Quaternius (*Fern*, *Bush*, *Grass*, *Grass Wispy*, *Mushroom*, *Rocks*, *Tree Stump with Moss*, *Wood Log with Moss*) |
| `Fog/FogBand_Far`, `FogBand_Mid`, `FogBand_Near` | Quads transparentes con `Generated/FogBand.png` (#cfeee4, alfa 0,06–0,16) | Procedural (definitivo). `ForestFogDrift` va en el slot y busca los renderers solo |
| `Fireflies` | Partículas con `Generated/Firefly.mat` (núcleo pequeño #e9f59a, halo tenue #b8d95a, HDR 1.15: sutiles, solo rozan el Bloom en el pico del parpadeo) | Procedural (definitivo) |

Para cambiar un asset: sustituye el FBX en `Art/Models` (mismo nombre y nombres de material) o cambia el builder.
Los modelos se colocan por altura/tamaño en metros, así que la escala del FBX no importa; el pivote debe estar en la
base.

## Lo que ya es definitivo

- `Scripts/ForestFireflies.cs`: 35 luciérnagas que deambulan alrededor de un punto fijo y se encienden y apagan
  suavemente (cada una a su ritmo). Los puntos se eligen una vez con la cámara para que la mayoría quede fuera del
  centro-abajo, donde está la persona.
- `Scripts/ForestFogDrift.cs`: desplaza la textura de la niebla de lado (cada banda a su velocidad y sentido) y la
  hace respirar un poco con ruido Perlin. Usa `MaterialPropertyBlock`: el material compartido no se toca.
- La cámara está quieta a propósito: el recorte de la webcam va encima y cualquier movimiento de cámara rompe la ilusión.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta
  (`Settings/FireflyForestVolume.asset`), 30 fps. Luz ambiente plana verde azulada oscura y `Moonlight` (direccional
  desde la luna, detrás de los árboles) para los materiales Lit.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay suelo oscuro; la línea de árboles queda a la altura de la
cabeza, sin nada que parpadee detrás. Las bandas de niebla media y cercana empiezan por encima de la línea de visión
hacia el suelo (1,3 m y 1 m), así que el suelo detrás de la persona conserva su textura en lugar de quedar gris. La
luna va arriba a la derecha, los pinos y el árbol seco cercanos enmarcan los bordes y las luciérnagas se reparten
sobre todo por los lados y el cielo bajo.
