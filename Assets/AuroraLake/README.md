# Aurora boreal sobre un lago

Escena: `Assets/Scenes/AuroraLake.unity`. Se regenera desde **Tools › Animated Background › Build Aurora Lake Scene**
(`Editor/AuroraLakeSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/`.

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Sky/SkyDome` | Esfera de 2000 m con `PH_SkyGradient` | Skybox o cúpula pintada de cielo nocturno (degradado + vía láctea suave) | Si pasa a Skybox de Lighting, borrar el slot entero. |
| `Sky/StarField` | Partículas con `PH_Star` (punto suave) | Sprite de estrella con algo de destello | Solo cambia el material del `ParticleSystemRenderer`; `StarField` se queda. |
| `Sky/ShootingStar` | Esfera + `TrailRenderer` con `PH_ShootingStar` | Textura de estela | Cambiar material del trail y de `Head`; `ShootingStar` se queda. |
| `Aurora/Ribbon_Main`, `Ribbon_High`, `Ribbon_Low` | Filas de quads aditivos animados por `AuroraCurtain` | Malla de cinta + shader de ruido desplazado (Shader Graph) | Al poner el asset real, quitar `AuroraCurtain` junto con el `Placeholder`. |
| `Landscape/Mountains_Back`, `Mountains_Front` | Cubos rotados como rombos, unlit planos | Mallas low-poly de cordillera (FBX) con material Lit | Usarán la luz `Rendering/Moonlight`. La base puede quedar bajo el agua (el reflejo la recorta). |
| `Landscape/Lake` | Plano con `M_LakeWater` + `PlanarReflection` | Puede quedarse así; opcional: textura normal para ondas | Mantener la capa **Water**: el reflejo la excluye. |

## Lo que ya es definitivo

- `Shared/Scripts/PlanarReflection.cs` + `Shared/Shaders/PlanarReflectionWater.shader`: reflejo plano del lago.
- `Scripts/StarField.cs`, `Scripts/ShootingStar.cs`: estrellas con parpadeo y estrella fugaz cada 20–40 s.
- `Shared/Scripts/CameraDrift.cs`: la cámara mira alrededor muy despacio para dar profundidad.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay montañas bajas y agua; el movimiento fuerte (aurora,
estrella fugaz) queda arriba y a los lados.
