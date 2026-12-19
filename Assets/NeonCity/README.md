# Ciudad neón tras la ventana

Escena: `Assets/Scenes/NeonCity.unity`. Se regenera desde **Tools › Animated Background › Build Neon City Scene**
(`Editor/NeonCitySceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con un hijo `Model` que contiene el asset real (instancia del FBX
de `Art/`, con materiales URP que crea el builder en `Art/Materials/`). Lo que sigue siendo provisional tiene un hijo
`Placeholder` hecho de primitivas, con materiales y texturas `PH_` en `Placeholders/`. Los scripts que deben
sobrevivir a un cambio de asset van en el slot, nunca dentro de `Model`/`Placeholder`.
Origen y licencia de cada asset: `Art/CREDITS.md`.

La cámara está en el origen mirando a +Z y **no se mueve** (sin `CameraDrift`): la webcam de la persona está quieta,
así que el marco de la ventana, que es parte de la habitación, también debe estarlo. El movimiento lo ponen los coches,
las ventanas que se encienden y el neón.

| Slot (jerarquía) | Contenido actual | Notas |
|---|---|---|
| `Sky/SkyBackdrop` | **Placeholder**: quad de 1400×800 m a z = 900 con `PH_SkyGradient` (#120725 → #3d1658 → #7a2a66) | Sigue provisional: un degradado limpio queda mejor que un HDRI real detrás de los edificios. Mantener el brillo rosa justo bajo el centro del plano. |
| `City/Buildings_Far` | `Model`: ~30 rascacielos reales (las seis torres de `Art/Buildings`, elegidas y giradas al azar con semilla fija) con `M_BuildingsFar` | Escalado uniforme por ancho, techo a la altura del diseño. La niebla de altura del shader funde la base con el brillo del horizonte. |
| `City/Buildings_Near` | `Model`: 10 rascacielos reales (Tower_Pointed/Stepped/Spire/Block/Deco/Round) con `M_BuildingsNear`, más `RadioMast` (antena real) con baliza roja `BeaconGlow` sobre la torre del letrero | El edificio en x ≈ 0.86 (Tower_Block) lleva el letrero; el builder busca su fachada con un rayo y pone el letrero 1.5 m delante. |
| `City/NeonSign_24H` | **Placeholder**: tubos de quads aditivos (7 segmentos "24H" + borde) con `PH_NeonTube`, halo `PH_NeonHalo`, panel `PH_NeonBacking` y resplandor `PH_NeonGlow` | Sigue procedural a propósito: no hay malla libre de un "24H" de neón, y los tubos aditivos con halo dan mejor neón que una malla emisiva. `CityNeonFlicker` actúa sobre todos los renderers del slot. |
| `Traffic/FlyingCar_01`…`05` | `Model`: coche flotante (Sports Car de Quaternius sin ruedas, `M_CarBody`/`M_CarGlass`/`M_CarTrim`, faros `M_CarHeadlight` y pilotos `M_CarTailLight` emisivos) + destello `LightGlow` + `TrailRenderer` en el slot | El slot es la parte trasera del coche (de ahí sale la estela); el morro apunta hacia donde vuela, girado 10° hacia la cámara. Izq→der faros cálidos, der→izq pilotos rosas. |
| `Interior/WindowFrame` | `Model`: banda superior y dos parteluces (cajas del builder) con `M_WindowFrame` (Unlit casi negro) y filo iluminado `M_WindowFrameEdge` | Geometría propia: a 3 m y casi negro, un modelo descargado no aportaría nada. Mantener los parteluces en x ≈ 0.265 y 0.735 del plano. |
| `Interior/Sill` | `Model`: tablero con `M_SillWalnut` (textura Smoked Walnut Veneer de Poly Haven, Lit brillante) | Su borde lejano queda al 86.5 % de la altura del plano. Lo iluminan `NeonSpill` (rosa), `WindowGlowLeft` y `RoomFill` (violeta). Recibe la sombra de las plantas. |
| `Interior/SillNeonReflection` | `Model`: mancha aditiva rosa `M_NeonReflection`, parpadea con el letrero | Se queda: desde este ángulo el alféizar brillante no puede reflejar el letrero. |
| `Interior/Plant_Left`, `Interior/Plant_Right` | `Model`: dos Houseplant low-poly de Quaternius con `NeonCity/RimSilhouette` (silueta oscura + filo de neón: violeta de la ventana a la izquierda, rosa del letrero a la derecha) | Estilizadas como el resto de la ilustración (nada de escaneos realistas). En las esquinas, por fuera de los parteluces: nunca tocan a la persona. Proyectan sombra suave sobre el alféizar (el shader tiene pase `ShadowCaster`). |

## Lo que ya es definitivo

- `Shaders/BuildingWindows.shader`: fachada con rejilla de ventanas procedural para las mallas reales. Cada malla
  lleva horneados en sus UV la posición en la fachada y su tamaño, así las ventanas caben enteras en cada paño y en
  cada retranqueo. Cada edificio sortea su rejilla, la forma de las ventanas, cuántas encienden y su tono; las
  encendidas van en grupos (oficinas) y hay plantas enteras apagadas. Unas pocas celdas cambian de estado cada
  25–50 s, sin scripts.
- `Shaders/RimSilhouette.shader`: props interiores como silueta plana con filo de neón hacia una dirección de luz.
- `Scripts/CityFlyingCar.cs`: cada coche cruza su carril cada 4–11 s, siempre en el mismo sentido.
- `Scripts/CityNeonFlicker.cs`: el letrero zumba muy levemente y cada 7–16 s titila un instante; arrastra el reflejo
  del alféizar y la luz `NeonSpill`. Usa `MaterialPropertyBlock`, nunca toca el material compartido.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom más fuerte (umbral 1, intensidad
  1.6) + viñeta, 30 fps. El perfil `Settings/NeonCityVolume` desactiva el tonemapping Neutral y el motion blur que
  añade el perfil de calidad de `PC_RPAsset`. Luz ambiente plana violeta oscura; `CityGlow` (direccional morada),
  `NeonSpill` (puntual rosa), `WindowGlowLeft` (puntual violeta junto al cristal izquierdo) y `RoomFill` (puntual violeta) iluminan los assets Lit (coches, alféizar), que no reflejan cielo (`_EnvironmentReflections` apagado: no hay skybox). `CityGlow`, `NeonSpill` y `WindowGlowLeft` dan sombra suave para asentar las plantas.

Los colores HDR (`_BaseColor` de los materiales aditivos, colores de ventana, `_EmissionColor`) se pasan a lineal en
el builder (`Hdr()`): Unity no convierte las propiedades `[HDR]` desde sRGB, y sin eso los tonos salen lavados.

## Encuadre

La persona tapa el centro inferior. Detrás de la cabeza solo hay edificios bajos y el brillo del horizonte; los
edificios altos, el letrero y los coches quedan a los lados y por encima de la cabeza. Los parteluces enmarcan a la
persona justo por fuera de los hombros, y las plantas quedan en las esquinas del alféizar.
