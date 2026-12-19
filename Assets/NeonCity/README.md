# Ciudad neón tras la ventana

Escena: `Assets/Scenes/NeonCity.unity`. Se regenera desde **Tools › Animated Background › Build Neon City Scene**
(`Editor/NeonCitySceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/`.

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

La cámara está en el origen mirando a +Z y **no se mueve** (sin `CameraDrift`): la webcam de la persona está quieta,
así que el marco de la ventana, que es parte de la habitación, también debe estarlo. El movimiento lo ponen los coches,
las ventanas que se encienden y el neón.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Sky/SkyBackdrop` | Quad de 1400×800 m a z = 900 con `PH_SkyGradient` (#120725 → #3d1658 → #7a2a66) | Cielo pintado (degradado + nubes bajas iluminadas por la ciudad) | Puede pasar a Skybox; mantener el brillo rosa justo bajo el centro del plano. |
| `City/Buildings_Far` | ~30 cubos altos con `PH_BuildingsFar` (shader `NeonCity/BuildingWindows`, ventanas tenues) | Siluetas de rascacielos lejanos (mallas o tarjetas con textura) | La niebla de altura del shader funde la base con el brillo del horizonte; si el asset trae su propio material, imitarla. |
| `City/Buildings_Near` | 10 cubos + coronas/antena con `PH_BuildingsNear` (ventanas ~1/3 encendidas, cálidas #ffcf7a y algunas cian #79e8ff, alguna se enciende/apaga) | Edificios modulares (FBX) con textura de fachada y máscara emisiva de ventanas | El shader funciona con cualquier malla con caras alineadas a los ejes; para mallas reales es mejor un Shader Graph con máscara de ventanas + el mismo ruido por celda y tiempo. El edificio en x ≈ 0.86 lleva el letrero. |
| `City/NeonSign_24H` | Tubos de quads aditivos (7 segmentos "24H" + borde) con `PH_NeonTube`, un halo ancho por tubo (`PH_NeonHalo`), panel oscuro `PH_NeonBacking` y resplandor en la pared `PH_NeonGlow` | Malla del letrero de neón con material emisivo rosa #ff5fd9 | `CityNeonFlicker` se queda en el slot y actúa sobre todos los renderers que cuelguen de él; con un material Lit poner `colorProperty` = `_EmissionColor`. |
| `Traffic/FlyingCar_01`…`05` | Quad con punto suave (`PH_CarHeadWarm` / `PH_CarHeadPink`) + `TrailRenderer` en el slot (`PH_CarTrailWarm` / `PH_CarTrailPink`) | Modelo pequeño de coche volador con faros/pilotos emisivos | `CityFlyingCar` y el `TrailRenderer` se quedan en el slot. El slot no gira: orientar el modelo dentro (izq→der faros cálidos, der→izq pilotos rosas). |
| `Interior/WindowFrame` | Banda superior y dos parteluces (cubos #0a0612) con filo iluminado `PH_WindowFrameEdge` | Marco de ventana interior (FBX) con material Lit oscuro | Mantener los parteluces en x ≈ 0.265 y 0.735 del plano: la persona queda entre los dos. Usará `Rendering/CityGlow` y `Rendering/NeonSpill`. |
| `Interior/Sill` | Cubo #0d0818 + quad superior `PH_SillTop` (filo claro #2a1d45 junto al cristal) | Alféizar (FBX) Lit, algo brillante | Su borde lejano debe quedar a ~86 % de la altura del plano. |
| `Interior/SillNeonReflection` | Quad aditivo rosa `PH_NeonReflection` sobre el alféizar, parpadea con el letrero | Nada: lo hará el alféizar real con smoothness alta y la luz `NeonSpill` | Al poner el alféizar real, borrar el slot y quitarlo de `extraRenderers` de `CityNeonFlicker`. |

## Lo que ya es definitivo

- `Shaders/BuildingWindows.shader`: fachada con rejilla de ventanas procedural (ruido por celda + tiempo), sin
  scripts ni un renderer por ventana. Unas pocas celdas cambian de estado cada 25–50 s.
- `Scripts/CityFlyingCar.cs`: cada coche cruza su carril cada 4–11 s, siempre en el mismo sentido.
- `Scripts/CityNeonFlicker.cs`: el letrero zumba muy levemente y cada 7–16 s titila un instante; arrastra el reflejo
  del alféizar y la luz `NeonSpill`. Usa `MaterialPropertyBlock`, nunca toca el material compartido.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom más fuerte (umbral 1, intensidad
  1.6) + viñeta, 30 fps. El perfil `Settings/NeonCityVolume` desactiva el tonemapping Neutral y el motion blur que
  añade el perfil de calidad de `PC_RPAsset` (el Neutral apaga el rosa del neón y los colores de las ventanas). `CityGlow` (direccional morada) y `NeonSpill` (puntual rosa) solo iluminan assets Lit.

Los colores HDR (`_BaseColor` de los materiales aditivos, colores de ventana) se pasan a lineal en el builder
(`Hdr()`): Unity no convierte las propiedades `[HDR]` desde sRGB, y sin eso los tonos del diseño salen lavados.

## Encuadre

La persona tapa el centro inferior. Detrás de la cabeza solo hay edificios bajos y el brillo del horizonte; los
edificios altos, el letrero y los coches quedan a los lados y por encima de la cabeza. Los parteluces enmarcan a la
persona justo por fuera de los hombros.
