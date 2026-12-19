# Bosque de luciérnagas

Escena: `Assets/Scenes/FireflyForest.unity`. Se regenera desde **Tools › Animated Background › Build Firefly Forest Scene**
(`Editor/FireflyForestSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

Un claro de bosque de noche bajo la luna: cielo en degradado, tres capas de árboles que se desplazan entre sí con el
balanceo de la cámara, bancos de niebla que derivan de lado y unas 35 luciérnagas que flotan y parpadean.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/` (texturas generadas por
código: degradado, luna, silueta de abeto, niebla, brillo de luciérnaga).

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Sky/SkyDome` | Esfera de 2000 m con `PH_SkyGradient` (#0a1824 arriba → #14403f en el horizonte) | Skybox o cúpula pintada de cielo nocturno | Si pasa a Skybox de Lighting, borrar el slot entero. |
| `Sky/Moon` | Quad aditivo con `PH_Moon` (disco #eef3dc + halo suave), orientado a la cámara | Textura de luna con halo (PNG con alfa) | Mantener el material aditivo (`AnimatedBackground/AdditiveUnlit`) y la posición arriba a la derecha. |
| `Forest/Ground` | Plano #081c1e + dos lomas (esferas aplastadas) que curvan la línea del suelo | Malla de terreno con la curva suave (FBX) | Material Lit para que la use `Rendering/Moonlight`. La zona centro-abajo queda tapada por la persona. |
| `Forest/Trees_Far` | ~50 quads con `PH_ConiferSilhouette` recortada (#1a4a4b) a z≈120–135 + franja base | Billboards o tarjetas de abetos lejanos (atlas con alfa) | Cutout/alpha clip, sin sombras. Más bajos en el centro para que el claro se lea abierto. |
| `Forest/Trees_Mid` | 8 quads con la misma silueta (#0f3134), más altos, a los lados | Abetos low-poly o billboards más detallados | Dejar el centro despejado. Si son mallas, material Lit. |
| `Forest/Trees_Near` | Cilindros Lit (troncos #061316) a los bordes, ramas cilíndricas, ramas de abeto (quads de la silueta tumbados) y dos abetos jóvenes | Troncos de corteza con ramas y tarjetas de agujas (FBX) | Usan `Rendering/Moonlight`, que viene de la luna y les da un borde de luz. No deben entrar al centro. |
| `Fog/FogBand_Far`, `FogBand_Mid`, `FogBand_Near` | Quads transparentes con `PH_FogBand` (#cfeee4, alfa 0,06–0,16) | Textura de niebla tileable en horizontal | `ForestFogDrift` va en el slot y busca los renderers solo: el material nuevo necesita `_BaseMap` y `_BaseColor` (URP Unlit). El borde inferior de la textura debe ser transparente. |
| `Fireflies` | Partículas con `PH_Firefly` (núcleo #f6ffc2, brillo #e6ff7a, HDR para el Bloom) | Sprite de luciérnaga con halo | Solo cambia el material del `ParticleSystemRenderer`; `ForestFireflies` se queda. |

## Lo que ya es definitivo

- `Scripts/ForestFireflies.cs`: 35 luciérnagas que deambulan alrededor de un punto fijo y se encienden y apagan
  suavemente (cada una a su ritmo). Los puntos se eligen una vez con la cámara para que la mayoría quede fuera del
  centro-abajo, donde está la persona.
- `Scripts/ForestFogDrift.cs`: desplaza la textura de la niebla de lado (cada banda a su velocidad y sentido) y la
  hace respirar un poco con ruido Perlin. Usa `MaterialPropertyBlock`: el material compartido no se toca.
- `Scripts/ForestCameraSway.cs` (en `Rendering/Camera Rig`): balanceo lento de la posición de la cámara (±0,55 m);
  es lo que hace que los troncos cercanos se deslicen sobre los árboles lejanos (paralaje).
- `Shared/Scripts/CameraDrift.cs` en la cámara, con amplitud reducida (0,8° / 0,3°).
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta
  (`Settings/FireflyForestVolume.asset`), 30 fps. Luz ambiente plana verde azulada oscura para los materiales Lit.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay suelo oscuro y niebla quieta; la línea de árboles queda a
la altura de la cabeza, sin nada que parpadee detrás. La luna va arriba a la derecha, los troncos y ramas cercanos
enmarcan los bordes y las luciérnagas se reparten sobre todo por los lados y el cielo bajo.
