# Fondo marino

Escena: `Assets/Scenes/Underwater.unity`. Se regenera desde **Tools › Animated Background › Build Underwater Scene**
(`Editor/UnderwaterSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con los scripts que lo animan. Los modelos reales están en
`Art/<Categoría>/` (fuentes y licencias en `Art/CREDITS.md`) y el builder los instancia como hijo `Model` del slot
(en los slots con varias piezas, `Model` es un grupo con una instancia por pieza). El builder también fija los
ajustes de importación de cada FBX y reasigna sus materiales embebidos (por nombre) a materiales URP Lit/Unlit que
crea en `Materials/` (`M_*`), teñidos para la luz fría y la niebla del agua. Los FBX estáticos se exportaron de
Blender con *Apply Transform*, así que su raíz no lleva la rotación de ejes y se pueden girar libremente.

Lo que sigue siendo procedural (el agua, los rayos, las burbujas, las cáusticas y el halo de la medusa) usa los
materiales y texturas `PH_*` de `Placeholders/`, generados por el builder.

| Slot (jerarquía) | Qué hay ahora | Notas |
|---|---|---|
| `Water/Backdrop` | Esfera de 900 m con `M_WaterBackdrop` (degradado `T_WaterGradient` según la altura de la mirada); sigue con hijo `Placeholder` | Se queda así: no le afecta la niebla. Si se cambia el degradado, el color del horizonte (v ≈ 0.36) debe seguir igual al color de la niebla. |
| `Water/LightRays` | 7 quads aditivos (`PH_LightRay`) colgados de pivotes a 36 m de altura, muy por encima del borde superior del plano; hijo `Placeholder` | Efecto procedural, se queda. Los rayos se alargaron desde su diseño original (pivote a 22 m) manteniendo su extremo inferior en el mismo sitio, así nunca se ve dónde empiezan; la textura es plena en su 40 % superior y se desvanece suave abajo. `LightRayPulse` anima opacidad y balanceo de cada hijo de `rayRoot`. |
| `Seabed/SandFloor` | `Art/Seabed/SandFloor.fbx`: malla de 140×120 m con dunas bajas (plana cerca de la cámara) generada en Blender, con arena con ondas de ambientCG (`Ground055S`, AO multiplicado en el color + normal map), `M_Sand` | Recibe la luz `Sunlight` y sus cáusticas; se pierde en la niebla. |
| `Seabed/Rocks_Left`, `Rocks_Right`, `Rocks_Far` | Rocas escaneadas de Poly Haven (`boulder_01`, `rock_07`, `rock_09` (losa), LOD1, texturas 1K + normal map) | Material Lit con tinte verde azulado y algo de emisión para que no queden negras. Las cercanas fuera de la silueta de la persona (x de pantalla < 0.3 o > 0.7). |
| `Seabed/Reef_Left`, `Reef_Right` (nuevos) | Coral de tubos naranja, coral ramificado rojo, anémonas, estrellas de mar y matas de algas (Poly Pizza) | Dan el color de la escena; algo de emisión para que se vean bajo la luz azul. |
| `Kelp/Kelp_L1…L4`, `Kelp_R1…R3`, `Kelp_FarL`, `Kelp_FarR` | `Art/Kelp/Kelp.fbx` (Seaweed de Mohabins, estirado a 12 m y riggeado con 8 huesos `Joint_00…07`), escalado a la altura de cada tallo, materiales `M_KelpA/B` de color liso | `KelpSway` dobla los huesos (`bendDegrees` 4.5). La textura de paleta original dejaba las hojas negras: no se usa. |
| `Life/Bubbles` | Partículas con `PH_Bubble` (aro + brillo), salen de los hijos `Vent_xx` | Procedural, se queda. |
| `Life/FishSchool_Orange` | 12 peces payaso de Quaternius (riggeados, clip de nado en bucle), `M_Clownfish*` naranja saturado con emisión | `FishSchool` mueve los `Fish_xx` de `Model` (= `fishRoot`); dentro, cada `Model` se gira según los huesos `Face`/`Tail` para mirar a +Z. Cada vez que aparece el banco, se desfasa el clip de cada pez. `wiggle` reducido (3°, 0.35 Hz). |
| `Life/FishSchool_Blue` | 18 cirujanos azules de Quaternius a 28 m, `M_BlueTang*` | Igual que el naranja. |
| `Life/Jellyfish` | Campana de `Art/Jellyfish/JellyBell.fbx` (solo la campana del modelo de Poly by Google: cúpula translúcida `M_JellyBell`, nervios `M_JellyStripes`, faldón) + 16 tentáculos y 4 brazos orales que son `LineRenderer` simulados (`Tentacles/`, materiales aditivos `M_JellyTentacle`, `M_JellyOralArm`) + halo `Glow` (`PH_JellyGlow`) | `JellyfishDrift`: ciclo de pulso (contracción rápida, relajación lenta, reposo); cada contracción empuja el cuerpo según su eje y entre pulsos se hunde despacio, con un muelle suave a su posición inicial, deriva y balanceo. `JellyfishBell`: deforma la malla (el margen se cierra hacia el eje, la cúpula se estira); el FBX se importa con Read/Write. `JellyfishTentacles`: cadenas Verlet en espacio de mundo ancladas al margen deformado, con arrastre del agua, leve peso, rigidez hacia la vertical y corriente lateral; subpasos fijos a 120 Hz, estable a 30 fps. |

Placeholders que quedan: solo los efectos procedurales de arriba (fondo, rayos, burbujas, cáusticas, halo).

## Lo que ya es definitivo

- `Shaders/UnderwaterBackdrop.shader`: degradado del agua según hacia dónde mira la cámara, sin niebla.
- Niebla lineal (2–45 m, `#083650`) y luz ambiental trilight (clara arriba, oscura abajo), puestas por el builder en la escena.
- `Rendering/Sunlight`: luz direccional fría desde arriba con cookie de cáusticas (`PH_Caustics`, procedural);
  `CausticsCookie` la desplaza despacio. Para cambiar las cáusticas basta con poner otra textura en el cookie de la luz.
- `Scripts/`: `FishSchool`, `KelpSway`, `JellyfishDrift`, `JellyfishBell`, `JellyfishTentacles`, `LightRayPulse`, `UnderwaterBubbles`, `CausticsCookie`.
- La cámara está quieta a propósito: el recorte de la webcam va encima y cualquier movimiento de cámara rompe la ilusión.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.

## Encuadre

La persona tapa el centro inferior del plano. Ahí solo hay arena y agua lisa; las rocas, el kelp, las burbujas y
la medusa van a los lados. Los peces naranjas cruzan por encima de la cabeza; el banco azul, lejano y difuminado,
pasa a media altura. Los rayos del centro son más cortos para que no lleguen detrás de la cabeza.
