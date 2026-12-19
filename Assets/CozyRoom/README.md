# Estudio lo-fi con lluvia

Escena: `Assets/Scenes/CozyRoom.unity`. Se regenera desde **Tools › Animated Background › Build Cozy Room Scene**
(`Editor/CozyRoomSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject con un hijo `Model` que contiene el asset real (FBX de `Art/`
instanciado como prefab) o, en paredes/suelo/estantes/ventana, cajas generadas por el builder con texturas reales.
Los scripts, luces y partículas van en el slot, nunca dentro de `Model`. Ya no queda ningún placeholder de
primitivas. Estilo: realista (PBR), con la luz de la propia habitación.

- `Art/`: modelos FBX, texturas y materiales URP (`Art/Materials`, los crea el builder). Autores y licencias en
  `Art/CREDITS.md` (todo CC0).
- `Generated/`: texturas y materiales de efectos generados por código (gota de lluvia, vapor, halos, cristal).
- El builder asigna los materiales URP a cada modelo por el nombre del material dentro del FBX (los materiales
  embebidos del FBX no se usan).

Coordenadas: la cara frontal de la pared es el plano z = 0 y el suelo y = 0; la cámara está en (0, 1.55, -5.5)
mirando a la pared.

| Slot (jerarquía) | Contenido actual | Notas |
|---|---|---|
| `Room/Wall` | Cajas alrededor del hueco de la ventana con enlucido proyectado real (`beige_wall_002`, Poly Haven, 2K): color, mapa de normales (fuerza 1.5) y rugosidad variable, a escala real (2.4 × 0.6 m por repetición), más una capa de manchas muy suaves a 3.7 m (`painted_plaster_wall` desenfocado, *detail albedo*) para que no se note la repetición | Geometría del builder (una pared es una caja). Las UV están en metros, así la textura casa entre bloques. La luz rasante de la lámpara y de la guirnalda saca el relieve. El hueco sigue en x -3.6…-1.6, y 1.0…2.9. |
| `Room/Skirting` | `Art/Room/Skirting.fbx`: zócalo moldurado de 12.7 cm (perfil de 1 m estirado a 16 m), pintura satinada | Modelado en Blender. |
| `Room/Floor` | Caja con `wood_floor` (Poly Haven) | Casi siempre queda detrás de la persona. |
| `Window/WindowFrame` | Marco y cruceta de cajas con `wood_table_001`; cristal `Generated/WindowGlass` | Geometría del builder. El cristal es transparente sin escribir profundidad. |
| `Window/Windowsill` | Tabla + faldón con `wood_table_001` | Geometría del builder. |
| `Window/CityBackdrop` | Quad 6×4.5 m unlit con `Art/City/CityNight_Shanghai.jpg` (recorte del HDRI `shanghai_bund`) | ~3 m detrás de la pared, para que la ventana tenga profundidad. |
| `Window/Rain` | Partículas estiradas (`Generated/RainDrop`, aditivo) | Definitivo. |
| `Plant/Pot` | `Art/Plant/PottedPlant_Pot.fbx` (maceta + tierra de `potted_plant_02`) | — |
| `Plant/Foliage` | `Art/Plant/PottedPlant_Leaves.fbx` (hojas, material recortado por alfa y a dos caras) | El pivote del slot está a la altura de la tierra (y 0.405): `CozySway` lo balancea desde ahí. En Blender se comprobó la parte opaca de cada hoja (muestreando el alfa) con la planta inclinada hasta 3.5° en 8 direcciones (más que el balanceo real, 2.8°): las hojas que tocaban o colgaban pegadas al borde se levantaron girándolas desde su raíz (hoja + tallo juntos) y las dos que no se podían salvar se quitaron. La tierra también se metió dentro de la maceta (asomaba por el cuello). Ninguna hoja atraviesa la pared, el borde ni la tierra en ningún momento. |
| `Shelf/ShelfBoard` | Dos tablas con escuadras, `wood_table_001` | Geometría del builder. El origen de `Shelf` es la cara superior del estante inferior junto a la pared; el superior está 0.75 m más arriba. |
| `Shelf/Books` | `Art/Books/Books_Lower.fbx`, `Books_Upper.fbx`, `Books_Stack.fbx` (tramos del `decorative_book_set_01`, cada libro con su portada) | Origen de cada modelo: extremo izquierdo del tramo, sobre el estante. |
| `Shelf/Mug` | `Art/Teacup/Teacup.fbx` (taza y platillo de `tea_set_01`) | El hijo `Steam` (partículas) es del slot y sale de la boca de la taza. |
| `FloorLamp` | `Art/FloorLamp/FloorLamp.fbx`: lámpara de pie modelada en Blender (base, pie negro satinado, portalámparas, araña, pantalla cónica de lino 1.99–2.36 m) con la bombilla `lightbulb_01` dentro. Objetos `Stand`, `Shade`, `ShadeInner`, `Bulb` | La pantalla usa `rough_linen` como color y como mapa de emisión. Luces del slot: `LampLight` (punto, brillo de la pantalla), `LampUp` y `LampDown` (focos hacia arriba y abajo: los abanicos de luz en la pared). `CozyLampGlow` hace respirar las tres luces, la emisión de pantalla/interior/bombilla y el `Halo`. |
| `FairyLights` | Guirnalda de feria: cable negro fino (malla de tubo generada por el builder) colgado de 5 ganchos cada 2.5 m con 22 cm de comba entre ganchos; 24 `Bulbs/Bulb_NN` con `Art/FairyLights/FestoonBulb.fbx` (bombilla `lightbulb_01` colgando de un portalámparas) y un `Halo` aditivo cada una | `CozyFairyLights` colorea y hace titilar el cristal (`bulbs`) y su halo (`halos`, mismo índice). Las 5 luces de `Lights` pintan la pared bajo la guirnalda. |

## Lo que ya es definitivo

- `Scripts/CozyLampGlow.cs`: la lámpara "respira" despacio (luces, emisión de pantalla y bombilla, halo; ±12 %).
- `Scripts/CozyFairyLights.cs`: bombillas (y sus halos) con colores alternos (#ffd27a, #ff9e7a, #ffe9b0) que titilan suave y lento.
- `Scripts/CozySway.cs`: balanceo suave de la planta.
- `Window/Rain`: lluvia de partículas detrás del cristal, gotas gruesas para que sobrevivan a la compresión.
- `Shelf/Mug/Steam`: vapor de la taza: volutas suaves (textura de ruido sin bordes duros, `Generated/SteamWisp.png`) con mezcla alfa en URP `Particles/Unlit` (el aditivo desaparecía sobre la pared iluminada). Salen despacio, frenan, se ensanchan ×4, se curvan con ruido y se desvanecen poco a poco durante 4.5–6 s. Sutil, no una columna.
- Luces: la habitación se ilumina con sus propias fuentes y la luz cae de forma natural: `FloorLamp` (punto + focos
  arriba/abajo), `FairyLights/Lights` (cálidas), `Window/WindowLight` (fría). `RoomFill` (direccional lavanda muy
  tenue) y un ambiente trilight oscuro solo evitan negros puros. Sin sombras.
- Cámara totalmente fija (sin `CameraDrift`): la imagen de la webcam va encima y cualquier movimiento rompe la ilusión.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.

## Encuadre

La persona tapa el centro inferior. El centro es pared lisa; la ventana con lluvia queda a la izquierda, el estante
con el vapor y la lámpara a la derecha, y la guirnalda arriba, por encima de la cabeza.
