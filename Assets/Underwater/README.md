# Fondo marino

Escena: `Assets/Scenes/Underwater.unity`. Se regenera desde **Tools › Animated Background › Build Underwater Scene**
(`Editor/UnderwaterSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/`; las texturas son
procedurales (degradados, rayos, burbuja, ondas de arena, cáusticas) generadas por el builder.

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Water/Backdrop` | Esfera de 900 m con `M_WaterBackdrop` (degradado `T_WaterGradient` según la altura de la mirada) | Puede quedarse así | No le afecta la niebla. Si se cambia el degradado, el color del horizonte (v ≈ 0.36) debe seguir igual al color de la niebla. |
| `Water/LightRays` | 7 quads aditivos (`PH_LightRay`) colgados de un pivote en la superficie | Mallas de rayos volumétricos o un shader de rayos con ruido | `LightRayPulse` anima opacidad y balanceo de cada hijo de `rayRoot`: pon cada rayo real como hijo de un grupo con el pivote arriba y asígnalo. |
| `Seabed/SandFloor` | Plano + 3 dunas (esferas aplastadas) con `PH_Sand` (ondas procedurales) | Malla de fondo arenoso con textura de arena y normal map | Material Lit: recibe la luz `Sunlight` y sus cáusticas. Que se pierda en la niebla antes de ~45 m. |
| `Seabed/Rocks_Left`, `Rocks_Right` | Esferas y cubos `PH_Rock` (#062538) en las esquinas inferiores | Rocas de arrecife (FBX) con material Lit oscuro | Deben quedar en las esquinas, fuera de la silueta de la persona (x de pantalla < 0.3 o > 0.7). |
| `Seabed/Rocks_Far` | Rocas grandes a 25–30 m, casi del color de la niebla | Mismas rocas, más grandes | Dan profundidad; la niebla hace el trabajo. |
| `Kelp/Kelp_L1…L4`, `Kelp_R1…R3`, `Kelp_FarL`, `Kelp_FarR` | Cadena de `Joint_xx` (cilindro + hoja) con `PH_KelpStem`, `PH_KelpBladeA/B` | Kelp con huesos (o con balanceo por vértice en el shader) | `KelpSway` dobla la lista `joints`: con un kelp riggeado asigna sus huesos; si el shader ya balancea, quita `KelpSway`. |
| `Life/Bubbles` | Partículas con `PH_Bubble` (aro + brillo), salen de los hijos `Vent_xx` | Sprite de burbuja | Solo cambia el material del `ParticleSystemRenderer`; `UnderwaterBubbles` y los `Vent_xx` se quedan (mueve los vents si mueves las rocas). |
| `Life/FishSchool_Orange` | 12 peces de primitivas (`PH_FishOrange`), cruzan izquierda → derecha cada 15–25 s | Pez naranja con animación de nado | `FishSchool` mueve los hijos de `fishRoot` respetando su posición inicial. Los peces deben mirar a +Z. Con animación de nado propia pon `wiggleFrequency` a 0. |
| `Life/FishSchool_Blue` | 18 peces pequeños (`PH_FishBlue`) a 28 m, cruzan derecha → izquierda | Pez azul pálido (puede ser el mismo modelo, otro material) | Igual que el naranja. Al estar lejos, basta un modelo low-poly. |
| `Life/Jellyfish` | Esfera translúcida + brillo aditivo + tentáculos (`PH_JellyBell`, `PH_JellyTentacle`, `PH_JellyGlow`) | Medusa rosa translúcida con animación de pulso | `JellyfishDrift` hace el balanceo; deja `bell` vacío si el modelo ya pulsa y ajusta `pulsePeriod` a su clip. |

## Lo que ya es definitivo

- `Shaders/UnderwaterBackdrop.shader`: degradado del agua según hacia dónde mira la cámara, sin niebla.
- Niebla lineal (2–45 m, `#083650`) y luz ambiental trilight (clara arriba, oscura abajo), puestas por el builder en la escena.
- `Rendering/Sunlight`: luz direccional fría desde arriba con cookie de cáusticas (`PH_Caustics`, provisional);
  `CausticsCookie` la desplaza despacio. Para cambiar las cáusticas basta con poner otra textura en el cookie de la luz.
- `Scripts/`: `FishSchool`, `KelpSway`, `JellyfishDrift`, `LightRayPulse`, `UnderwaterBubbles`, `CausticsCookie`.
- `Shared/Scripts/CameraDrift.cs`: la cámara mira alrededor muy despacio para dar profundidad.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay arena y agua lisa; las rocas, el kelp, las burbujas y
la medusa van a los lados. Los peces naranjas cruzan por encima de la cabeza; el banco azul, lejano y difuminado,
pasa a media altura. Los rayos del centro son más cortos para que no lleguen detrás de la cabeza.
