# Editor de escenas

Escena: `Assets/Scenes/SceneEditor.unity`. Se regenera desde **Tools › Animated Background › Build Scene Editor Scene**
(`Editor/SceneEditorSceneBuilder.cs`); antes hay que haber construido las escenas de los fondos, porque de ahí salen el
cielo, la luz y las piezas. Va siempre **la última** en la lista de build: `SceneSwitcher` la deja fuera de los fondos
(ni flechas ni menú).

Se abre en el programa desde el menú (Tab › **Editor de escenas**) y se sale con **Salir**, que vuelve al fondo de antes.

## Cómo funciona

- Se edita exactamente lo que sale por la cámara virtual. El panel, el recuadro de selección, los controles en pantalla
  y la ayuda (botón **?**) solo se ven en la ventana.
- **Piezas**: clic para elegir una (la caja de sus mallas más cercana bajo el ratón), arrastrar para moverla a la misma
  distancia, rueda para acercarla o alejarla, Mayús + rueda para el tamaño, Supr para borrarla, Ctrl+D duplicar.
- **Controles en pantalla** (`Scripts/SceneEditorGizmo.cs`, dibujados con `GizmoLines`): W flechas para mover por un eje,
  E aros para girar, R tirador para escalar. También con los botones Mover / Girar / Escalar del panel.
- **Cámara**: es parte de la escena (`SceneDoc.camera`: posición, giro y campo de visión). Botón derecho para mirar y,
  con él pulsado, W A S D / Q E para volar (Mayús más rápido); botón central para desplazarla; rueda sin pieza elegida
  para avanzar. Campo de visión (15–90°) y **Encuadre inicial** en el panel.
- **Persona**: oculta mientras se edita; el botón **Persona** (o P) la muestra. Al salir vuelve como estaba.
- Ctrl+Z / Ctrl+Y deshacer y rehacer (100 pasos, también los cambios de cámara), Ctrl+S guardar.
- La escena es un `SceneDoc` (`Scripts/SceneDoc.cs`): solo ids del catálogo con posición, giro y tamaño, y la cámara, en
  JSON. Se guarda en `persistentDataPath/Drafts/draft.json` cada 10 s si ha cambiado, al salir y con Ctrl+S.
- La barra de capacidad es lo que ocupa ese JSON frente a 64 KB (y como mucho 300 piezas): llena, no deja añadir más.

## Catálogo

`Catalog/PieceCatalog.asset`, que hace el builder copiando objetos de las escenas de los fondos (sin los scripts que los
desplazan; los que solo los animan en su sitio se quedan). **Los ids no se cambian ni se borran nunca**: las escenas
guardadas los usan. La categoría es lo que va antes de la `/` y sale como pestaña en el panel. Los nombres traducidos son
las claves `piece.<id>` y `category.<categoría>` de la tabla UI (`Editor/SceneEditorStrings.cs` añade las que falten).

| Categoría | Ids | De dónde sale |
|---|---|---|
| Islas | `islands/large`, `medium`, `small` | Floating Islands: `Islands/Island_Big`, `Island_Right`, `Island_Top` |
| Árboles | `trees/pine-1..3`, `bush-round`, `bush-flowers` | FBX de `FloatingIslands/Art/Trees` |
| | `trees/fir-a`, `fir-b`, `fir-c` | Aurora Lake: `Landscape/Forest` |
| | `trees/dead` | Firefly Forest: `Forest/Trees_Near` |
| Plantas | `plants/fern`, `mushrooms`, `stump`, `log` | Firefly Forest: `Forest/Undergrowth` |
| Rocas | `rocks/mossy` | Aurora Lake: `Landscape/ShoreRocks` |
| | `rocks/boulder`, `rock` | Underwater: `Seabed/Rocks_Left` |
| Cielo | `sky/cloud-long`, `cloud-puffy`, `sun` | Floating Islands: `Clouds/…`, `Sky/Sun` |
| | `sky/moon` | Firefly Forest: `Sky/Moon` |
| Ciudad | `city/tower-pointed`, `tower-spire`, `tower-round`, `tower-block`, `hover-car`, `neon-24h` | Neon City |
| Mar | `sea/tube-coral`, `branch-coral`, `anemone`, `seaweed`, `starfish`, `kelp`, `jellyfish` | Underwater |
| Casa | `home/plant`, `books`, `teacup`, `lamp` | Cozy Room |

## Lo que falta (siguientes iteraciones)

Otros entornos además del atardecer, miniatura y exportar/importar `.matte`, varias escenas guardadas y usarlas como
fondo, publicar en el Workshop.
