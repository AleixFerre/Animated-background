# Islas flotantes al atardecer

Escena: `Assets/Scenes/FloatingIslands.unity`. Se regenera desde **Tools › Animated Background › Build Floating Islands Scene**
(`Editor/FloatingIslandsSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/` (las texturas se pintan por
código en el builder: degradados, puntos suaves, nubes de gaussianas, silueta de ballena, vetas de agua).

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

La cámara está en el origen mirando a +z sin inclinación; el builder coloca todo con `ScreenPoint(sx, sy, distancia)`
(fracciones de pantalla), así que para mover algo en el encuadre basta con cambiar esas fracciones.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Sky/SkyDome` | Esfera de 2000 m con `PH_SkyGradient` (#7db4ec → #d9c6d8 → #f8c9a6) | Skybox o cúpula con degradado de atardecer pintado | El horizonte cae en v = 0.5 y el encuadre solo ve v 0.39–0.61. Si pasa a Skybox de Lighting, borrar el slot. |
| `Sky/Sun` | Dos quads aditivos: disco `PH_Sun` (#fff6dc, HDR, hace bloom) y halo `PH_SunHalo` | Sprite/flare de sol suave | Mantener aditivo para que no oscurezca el cielo. La luz que ilumina las islas es `Rendering/Sunlight`, aparte. |
| `Sky/Whale` | Quad con `PH_WhaleSilhouette`, `PH_Whale` (#3d5a80 al 22 %) | Modelo o sprite de ballena en silueta | `IslandsWhaleGlide` se queda: mueve, ondula y hace el fundido escribiendo `_BaseColor` en los renderers de su lista; poner ahí los del modelo (material transparente con `_BaseColor`). Mira a +x. |
| `Sky/Birds` | 4 pájaros en V: esfera + 2 alas (pivote + cubo) con `PH_Bird` | Bandada de pájaros con animación de aleteo | `IslandsBirdFlight` se queda; vaciar su lista `wings` si el modelo trae su propia animación. El slot se refleja en x para mirar hacia donde vuela: el modelo debe mirar a +x. |
| `Clouds/Cloud_Far*` | Quads con `PH_CloudWide` / `PH_CloudPuffy` (transparentes) | Sprites o mallas de nube suaves | `IslandsCloudDrift` los desplaza y los recoloca al salir del plano (`halfSpan`). |
| `Clouds/Cloud_NearLeft`, `Cloud_NearRight` | Quads grandes con `PH_CloudNear` en las esquinas inferiores | Nubes de primer plano | Solo se balancean (`speed` = 0) para quedarse en su esquina. |
| `Islands/Island_Big`, `Island_Right`, `Island_Top` | Cilindro de hierba `PH_Grass` + esferas aplastadas de roca `PH_Rock` que se afilan hacia abajo | Mallas low-poly de isla (ProBuilder/Blender), material Lit | `IslandBob` (flotación) está en el slot. El `Placeholder` va escalado al radio de la isla e inclinado hacia cámara (16–24°): el asset real conviene modelarlo o rotarlo igual. Origen del slot = nivel de la hierba. |
| `Islands/*/Trees` | Árboles de cilindro + esferas (`PH_TreeTrunk`, `PH_CanopyDark`, `PH_CanopyLight`) | Árboles low-poly | Slot aparte para cambiarlos sin tocar la isla; flotan con ella al ser hijos del slot de la isla. |
| `Islands/Island_Big/Waterfall` | Quad con `Materials/M_Waterfall` (vetas `PH_WaterfallStreaks`) + partículas `Mist` (`PH_Mist`) | Malla de cascada + el mismo shader o uno de Shader Graph; textura de vetas/espuma real | Cae desde el borde exterior izquierdo, por delante de la roca (si una roca queda delante del quad, el chorro parece cortarse). El borde superior del quad es el labio de la isla. `M_Waterfall` y el shader son definitivos; solo cambia la textura. `Mist` está fuera de `Placeholder`: se queda, cambiar solo su material. |

## Lo que ya es definitivo

- `Shaders/Waterfall.shader` + `Materials/M_Waterfall.mat`: dos capas de vetas que bajan a distinta velocidad, el chorro se
  ensancha hacia abajo y se desvanece en la niebla. No necesita script.
- `Scripts/IslandBob.cs`: cada isla sube y baja despacio con su propio periodo y fase, con un leve balanceo.
- `Scripts/IslandsCloudDrift.cs`, `Scripts/IslandsBirdFlight.cs` (bandada cada 25–50 s),
  `Scripts/IslandsWhaleGlide.cs` (una pasada cada ~2,5 min con fundido en los extremos).
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom suave + viñeta ligera, 30 fps,
  `CameraDrift`. El perfil `Settings/FloatingIslandsVolume` pone **Tonemapping = None**: el volumen por defecto del
  pipeline aplica Neutral y apaga los pasteles del cielo. Luz direccional cálida `Sunlight` desde la derecha + luz ambiental trilight (sin skybox), para que las
  islas tengan un lado iluminado (#9c7660) y otro en sombra (#7d5c4b aprox.).

## Encuadre

La persona tapa el centro inferior. Ahí solo hay cielo liso que pasa de lila a melocotón; las islas grandes están a los
lados, la pequeña arriba en el centro (por encima de la cabeza) y la ballena y los pájaros en la franja alta. Todo se
mueve despacio: nubes de 2–3 m/s a cientos de metros, islas ±0,6–0,8 m.
