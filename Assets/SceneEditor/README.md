# Editor de escenas (primera versión)

Escena: `Assets/Scenes/SceneEditor.unity`. Se regenera desde **Tools › Animated Background › Build Scene Editor Scene**
(`Editor/SceneEditorSceneBuilder.cs`); antes hay que haber construido Floating Islands, porque de ahí salen el cielo, la luz
y las piezas. Va siempre **la última** en la lista de build: `SceneSwitcher` la deja fuera de los fondos (ni flechas ni menú).

Se abre en el programa desde el menú (Tab › **Editor de escenas**) y se sale con **Salir**, que vuelve al fondo de antes.

## Cómo funciona

- La cámara es la de los fondos (fija, mirando a +z): se edita exactamente lo que sale por la cámara virtual. El panel,
  el recuadro de selección y los avisos solo se ven en la ventana.
- Clic para elegir una pieza (la caja de sus mallas más cercana bajo el ratón), arrastrar para moverla a la misma
  distancia, rueda para acercarla o alejarla, Mayús + rueda para el tamaño, Q / E para girarla, Supr para borrarla,
  Ctrl+D duplicar, Ctrl+Z / Ctrl+Y deshacer y rehacer (100 pasos), Ctrl+S guardar.
- La escena es un `SceneDoc` (`Scripts/SceneDoc.cs`): solo ids del catálogo con posición, giro y tamaño, en JSON.
  Se guarda en `persistentDataPath/Drafts/draft.json` cada 10 s si ha cambiado, al salir y con Ctrl+S.
- La barra de capacidad es lo que ocupa ese JSON frente a 64 KB (y como mucho 300 piezas): llena, no deja añadir más.

## Catálogo

`Catalog/PieceCatalog.asset`, que hace el builder. **Los ids no se cambian ni se borran nunca**: las escenas guardadas
los usan. Los nombres traducidos son las claves `piece.<id>` de la tabla UI (`Editor/SceneEditorStrings.cs` añade las
que falten).

| Id | Pieza | De dónde sale |
|---|---|---|
| `islands/large`, `islands/medium`, `islands/small` | Islas con sus árboles, cascadas y rocas, flotando | `Islands/Island_Big`, `Island_Right`, `Island_Top` de Floating Islands (`Catalog/Pieces/Island_*.prefab`) |
| `trees/pine-1..3`, `trees/bush-round`, `trees/bush-flowers` | Pinos y arbustos sueltos | FBX de `FloatingIslands/Art/Trees` |
| `sky/cloud-long`, `sky/cloud-puffy` | Nubes, quietas | `Clouds/Cloud_FarHigh`, `Cloud_FarRight` sin su deriva |
| `sky/sun` | Sol con halo | `Sky/Sun` |

## Lo que falta (siguientes iteraciones)

Animaciones del catálogo, otros entornos además del atardecer, miniatura, exportar/importar `.matte`, varias escenas
guardadas y usarlas como fondo.
