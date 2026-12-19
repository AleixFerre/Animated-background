# Estudio lo-fi con lluvia

Escena: `Assets/Scenes/CozyRoom.unity`. Se regenera desde **Tools › Animated Background › Build Cozy Room Scene**
(`Editor/CozyRoomSceneBuilder.cs`). Al regenerarla se pierde cualquier cambio hecho a mano en la escena.

## Cómo está organizada

Cada elemento visible es un **slot**: un GameObject que recibirá el asset real, con un hijo `Placeholder` hecho de
primitivas. Los scripts, luces y partículas que deben sobrevivir al cambio van en el slot, nunca dentro de `Placeholder`.
Los materiales y texturas provisionales llevan el prefijo `PH_` y están en `Placeholders/` (texturas generadas por código).

Para cambiar un placeholder por el asset real: arrastra el asset dentro del slot, ajusta posición/escala y borra
(o desactiva) su `Placeholder`.

Coordenadas: la cara frontal de la pared es el plano z = 0 y el suelo y = 0; la cámara está en (0, 1.55, -5.5)
mirando a la pared. Los placeholders usan materiales **Lit**, igual que los modelos reales.

| Slot (jerarquía) | Placeholder actual | Asset real previsto | Notas al reemplazar |
|---|---|---|---|
| `Room/Wall` | 4 cubos alrededor del hueco de la ventana + zócalo, `PH_Wall`, `PH_Baseboard` | Pared de la habitación (FBX) con hueco de ventana, material Lit | El hueco debe seguir en x -3.6…-1.6, y 1.0…2.9: la lluvia y la ciudad se ven a través de él y la pared tapa lo que cae fuera. |
| `Room/Floor` | Cubo con `PH_FloorBoards` (tarimas) | Suelo de madera (FBX o plano con textura) | Casi siempre queda detrás de la persona; no hace falta detalle. |
| `Window/WindowFrame` | Marco de cubos (`PH_WindowFrame`), cruceta y cristal `PH_WindowGlass` | Ventana (FBX) con marco y cristal transparente | El cristal debe ser transparente sin escribir profundidad, o tapará la lluvia. |
| `Window/Windowsill` | Tabla + faldón, `PH_Windowsill` | Alféizar (parte de la ventana o FBX aparte) | — |
| `Window/CityBackdrop` | Quad 6×4.5 m con `PH_CityNight` (unlit, cielo + edificios + ventanas encendidas) | Placa/foto de ciudad nocturna pintada | Mantener unlit y a ~3 m detrás de la pared: el leve paralaje con la cámara viene de ahí. |
| `Window/Rain` | Partículas estiradas con `PH_RainDrop` (aditivo) | — (definitivo) | Solo cambiar el material si se quiere otra textura de gota. |
| `Plant/Pot` | Cilindros, `PH_Pot`, `PH_Soil` | Maceta (FBX) | — |
| `Plant/Foliage` | Abanico de esferas aplastadas, `PH_Leaf`, `PH_LeafDark` | Hojas de la planta (FBX) | El pivote del slot es la boca de la maceta: `CozySway` lo hace balancear. Colocar el modelo con la base de las hojas en el origen del slot. |
| `Shelf/ShelfBoard` | Dos tablas con escuadras (inferior 1.8 m, superior 1.1 m), `PH_Shelf` | Estantes de pared (FBX) | El origen del grupo `Shelf` es la cara superior del estante inferior junto a la pared; el superior está 0.75 m más arriba. |
| `Shelf/Books` | Cubos de colores con `PH_Book_0…5` (lomo con bandas): 13 de pie abajo, una pila tumbada y 5 de pie arriba | Libros (FBX, uno o varios) | — |
| `Shelf/Mug` | Cilindro + asa, `PH_Mug` | Taza (FBX) | El hijo `Steam` (partículas) es del slot y se queda; recolocarlo sobre la boca de la taza real. |
| `FloorLamp` | Base, poste y pantalla de cilindros; `PH_LampPole`, `PH_LampShade` (emisivo) | Lámpara de pie (FBX) con pantalla emisiva | `LampLight` y `Halo` se quedan. En `CozyLampGlow`, asignar el renderer de la pantalla real a `emissive` (toma su emisión como base). |
| `FairyLights` | Cable de cilindros + 28 bombillas esféricas, `PH_FairyWire`, `PH_FairyBulb` | Guirnalda de luces (FBX), bombillas con material emisivo | `CozyFairyLights` necesita la lista `bulbs` con los renderers de cada bombilla (les pone color y emisión). Las 4 luces de `Lights` se quedan. |

## Lo que ya es definitivo

- `Scripts/CozyLampGlow.cs`: la lámpara "respira" despacio (luz, emisión de la pantalla y halo, ±12 %).
- `Scripts/CozyFairyLights.cs`: bombillas con colores alternos (#ffd27a, #ff9e7a, #ffe9b0) que titilan suave y lento.
- `Scripts/CozySway.cs`: balanceo suave de la planta.
- `Window/Rain`: lluvia de partículas detrás del cristal, gotas gruesas para que sobrevivan a la compresión.
- `Shelf/Mug/Steam`: vapor de la taza (partículas aditivas con ruido).
- Luces: `RoomFill` (direccional violeta tenue), `Window/WindowLight` (luz fría de la ventana), `FloorLamp/LampLight`
  y `FairyLights/Lights` (cálidas), más ambiente plano violeta. Sin sombras: es más barato y no hace falta.
- `Shared/Scripts/CameraDrift.cs` muy suave (0.5° / 0.2°): solo para que la ciudad se deslice tras la ventana.
- `Rendering`: cámara → `SpoutBackground` (1280×720) → Spout `UnityBackground`, Bloom + viñeta, 30 fps.

## Encuadre

La persona tapa el centro inferior. El centro es pared lisa; la ventana con lluvia queda a la izquierda, el estante
con el vapor y la lámpara a la derecha, y la guirnalda arriba, por encima de la cabeza.
