# Editor de escenas

Escena: `Assets/Scenes/SceneEditor.unity`. Se regenera desde **Tools › Animated Background › Build Scene Editor Scene**
(`Editor/SceneEditorSceneBuilder.cs`); antes hay que haber construido las escenas de los fondos, porque de ahí salen el
cielo, la luz y las piezas. Va siempre **la última** en la lista de build: `SceneSwitcher` la deja fuera de los fondos
(ni flechas ni Biblioteca).

Se abre en el programa desde el estudio (**Editor** en la barra de la izquierda, **+ Nueva escena** o **Editar** en una de
**Mis escenas** en la Biblioteca) y se sale con **Salir** (arriba a la derecha de su barra; en el editor no sale el botón
del estudio, que sigue abriéndose con Tab), que vuelve al fondo de antes.

La misma escena de Unity sirve para **enseñar** una de "Mis escenas" como fondo, sin el panel
(`SceneSwitcher.PlayUserScene`): `SceneSwitcher.Editing` dice a `SceneEditorController` si edita o solo enseña.

## Mis escenas

`Scripts/MyScenes.cs`. Cada escena en `persistentDataPath/Scenes/<id>/` (`scene.json`, `thumbnail.png`, `info.json` con el
título y las fechas); el id es un GUID sin guiones. En la **Biblioteca** del estudio salen con los demás fondos (y solas con
el filtro **Mis escenas**), con su miniatura: clic o **Usar** para ponerla de fondo, **Editar** para abrirla en el editor y
**Publicar**; arriba, **+ Nueva escena**. Con las
flechas van detrás de los fondos de Matte Studio, y el programa recuerda también si la última elegida era una de estas.

En el editor, a la izquierda solo está el **catálogo**, que se pliega (botón de arriba a la izquierda o C) para ver la
escena entera. Todo lo demás va en una barra fina arriba, con iconos (Lucide) y su nombre y tecla al pasar el ratón: a la
izquierda el nombre de la escena (se cambia escribiendo), la capacidad, deshacer, rehacer, guardar y **…** con **Nueva**,
**Copiar**, **Borrar** (pide un segundo clic: "¿Seguro?"), importar, exportar y salir; en el centro las herramientas de
Unity (mano / mover / girar / escalar, centro o pivote, local o global); a la derecha la cámara (campo de visión, reencuadrar, persona, animar) y la ayuda con las teclas. **Importar** no pisa la escena abierta: el
archivo pasa a ser una escena nueva de la lista, con su título. La miniatura se hace al guardar (cada 10 s si hay
cambios, al salir, con Ctrl+S).

El borrador único de la versión anterior (`Drafts/draft.json`) pasa solo a ser la primera escena y se queda al lado como
`draft.migrated.json`.

## Animaciones

`Scripts/PieceAnimations.cs` (las definiciones y la cuenta) y `Scripts/PieceAnimator.cs` (las aplica). Al elegir una pieza
sale a la derecha su panel: Duplicar, Borrar y sus animaciones (hasta 3): añadir, quitar (×) y una barra por ajuste.
Dependen solo del tiempo y de sus ajustes; los ejes son los de la pieza (gírala para cambiar hacia dónde se mueve) y las
distancias, en metros aunque esté escalada. **Animar** (en Cámara) las para mientras colocas.

| Id | Ajustes |
|---|---|
| `anim/float` Flotar | `height` 0–10 m, `period` 1–60 s, `phase` 0–1 |
| `anim/sway` Balancear (sobre su eje Z) | `angle` 0–45°, `period` 0,5–60 s, `phase` |
| `anim/spin` Girar (sobre su eje Y) | `speed` −180–180 °/s |
| `anim/pulse` Latir (tamaño) | `amount` 0–0,5, `period` 0,2–60 s, `phase` |
| `anim/drift` Desplazar (ida y vuelta) | `x` `y` `z` −50–50 m, `period` 1–120 s, `phase` |
| `anim/light` Luz (puntual, sin sombras, a un 70 % de la altura del modelo; en pausa no parpadea) | `intensity` 0–20, `range` 0,5–100 m, `temperature` 1000–12000 K, `flicker` 0–1, `phase` |

Cada pieza va en tres objetos: el de la pieza (posición, giro y tamaño del documento), `Motion` (lo que mueven las
animaciones) y el modelo. **Los ids y los nombres de ajuste no se cambian ni se borran nunca.** El desfase de una animación
nueva sale al azar y se guarda, así dos piezas iguales no se mueven a la vez.

## Cómo funciona

- Se edita exactamente lo que sale por la cámara virtual. El panel, el recuadro de selección, los controles en pantalla
  y la ayuda (botón **?**) solo se ven en la ventana. La ventana enseña la imagen a su tamaño en píxeles
  (`Supersampler.DisplayAt`), no la de 1280×720 estirada; a la cámara virtual le llega esa misma imagen reducida.
- **Controles = los de la vista Scene de Unity.** Velocidades, colores, medidas y teclas salen del código de referencia
  de Unity (UnityCsReference: `SceneViewMotion`, `PositionHandle`, `RotationHandle`, `Disc`, `FreeRotate`,
  `ScaleHandle`, `SliderScale`, `SceneView.Frame`), así que quien sepa usar Unity ya sabe usar el editor.
- **Piezas**: clic para elegir una (al soltar, si el ratón casi no se ha movido; la caja de sus mallas más cercana bajo
  el ratón), clic en el vacío o Esc para ninguna, Supr para borrarla, Ctrl+D duplicar. Como en Unity, la pieza no se
  arrastra por el cuerpo: se mueve con sus controles.
- **Controles en pantalla** (`Scripts/SceneEditorGizmo.cs`, dibujados con `GizmoLines`), con las herramientas de Unity
  (también en el centro de la barra de arriba):
  - **Q mano**: sin controles; arrastrar con el izquierdo desplaza la vista.
  - **W mover**: flechas por eje (rojo x, verde y, azul z) y cuadrados de plano hacia la cámara; con Mayús, un
    cuadrado en el centro mueve en el plano de la pantalla.
  - **E girar**: un aro por eje (la mitad de delante), el aro gris de fuera gira en el plano de la pantalla y dentro
    se gira libre. Al girar se ve el ángulo como un quesito.
  - **R escalar**: las piezas tienen un solo tamaño, así que es la escala "proporciones fijas" de Unity (en gris):
    cualquier eje o el cubo del centro escala la pieza entera.
  - **Z** centro de las mallas / pivote de la pieza (girar y escalar se hacen a su alrededor); **X** ejes locales /
    globales. Por defecto, Centro y Local, como en Unity. La herramienta y estos dos se recuerdan mientras el
    programa siga abierto.
  - **Ctrl** al arrastrar: en pasos de 0,25 m, 15° y ×1 (los de Unity por defecto). Un eje casi de frente a la cámara
    se desvanece y no se coge. Los controles miden siempre 80 puntos en pantalla.
- **Cámara**: es parte de la escena (`SceneDoc.camera`: posición, giro y campo de visión). Como en Unity mira a un
  **pivote** que tiene delante (no se guarda; al abrir la escena, a la distancia mediana de las piezas):
  - **Alt + izquierdo** orbita alrededor del pivote; **botón central** (o Alt + central, Ctrl+Alt + izquierdo, o la
    mano) desplaza, con el pivote bajo el ratón (Mayús ×4).
  - **Rueda**: acerca o aleja hacia el pivote un 4,5 % por muesca; **Alt + derecho** arrastrando: derecha / abajo
    acerca.
  - **Botón derecho**: mirar (0,003 rad por punto); con él pulsado W A S D / Q E vuelan a 9 m/s que aceleran mientras
    se mantiene la tecla (Mayús ×5) y la rueda cambia la velocidad de la cámara (0,01–2×). Las **flechas** vuelan
    sin el botón.
  - **F** encuadra la pieza elegida en medio segundo: el pivote a su centro y la distancia que deja ver entera la
    esfera que la envuelve.
  - Campo de visión (15–90°) y **Reencuadrar** a la derecha de la barra de arriba. La cámara se mueve sin redondear y
    al documento va redondeada (1 cm, 0,1°).
  - Diferencias con Unity a propósito: la cámara no da la vuelta por arriba ni por abajo (±89°), una sola pieza
    elegida (sin recuadro de selección ni Mayús/Ctrl + clic), sin herramientas T / Y ni ajuste a vértices (V), y la
    selección usa la caja de las mallas, no los píxeles.
- **Fotogramas**: los fondos van a 30 fps (lo que envía Teams; `FrameRateCap`), pero mientras se edita se dibuja a la
  frecuencia de la pantalla (30–240; 60 si Windows no la da) para que mover la cámara y los controles vaya fluido.
  Al salir del editor, o si la escena sale de fondo, vuelve a 30. La cámara virtual sigue recibiendo sus fotogramas.
- **Persona**: oculta mientras se edita; el botón **Persona** (o P) la muestra. Al salir vuelve como estaba.
- Ctrl+Z / Ctrl+Y deshacer y rehacer (100 pasos, también los cambios de cámara), Ctrl+S guardar.
- La escena es un `SceneDoc` (`Scripts/SceneDoc.cs`): solo ids del catálogo con posición, giro, tamaño y animaciones, y la
  cámara, en JSON. Se guarda en "Mis escenas" cada 10 s si ha cambiado, al salir y con Ctrl+S.
- La barra de capacidad es lo que ocupa ese JSON frente a 64 KB (y como mucho 300 piezas): llena, no deja añadir más.

## Archivo .matte

**Exportar** / **Importar** en el menú **…** de la barra (`Scripts/SceneEditorController.Files.cs`). Es un zip con exactamente tres partes
(`Scripts/MattePackage.cs`), o cuatro si viene firmada del Workshop (ver abajo):

| Parte | Qué es |
|---|---|
| `manifest.json` | formato (1), programa y versión, fecha, título, descripción, si se puede remezclar (y de cuál es remezcla), y tamaño y SHA-256 de las otras dos |
| `scene.json` | el `SceneDoc`: formato 1 sin animaciones, 2 con ellas (una escena sin animaciones se sigue escribiendo con el 1) |
| `thumbnail.png` | 480×270, de la textura en la que pinta la cámara: sin la persona ni el panel |

Abrir un `.matte` desde fuera (doble clic, "Abrir con"; el instalador de Windows asocia la extensión) lo importa igual,
en el editor (`Assets/Shared/Scripts/OpenedFiles.cs`). Si Matte Studio ya está abierta, la que se abre le pasa el archivo
y se cierra: por eso "Force Single Instance" está desactivado en Player Settings. Sin el instalador (la versión portable
y la de itch.io), la app registra `.matte` y `mattestudio://` para el usuario al arrancar (`Assets/Shared/Scripts/FileLinks.cs`),
salvo que ya estén registrados por el instalador.

Al importar no se da nada por bueno: archivo de 1 MB como mucho; ni más ni menos partes (ni rutas); cada parte con su tope
leyendo de verdad, no lo que diga el zip (manifiesto 4 KB, escena 64 KB, miniatura 512 KB); hashes que cuadren; PNG de
verdad; escena estricta (`SceneDoc.Read(json, strict: true, …)` con el lector propio `Scripts/StrictJson.cs`: ningún
campo de más ni repetido, profundidad máxima 8, cámara, números finitos y en rango, tamaño > 0, como mucho 3 animaciones por
pieza y ajustes dentro de su rango) y solo ids del catálogo, animaciones y entornos de esta versión. Un formato, pieza,
animación, ajuste o entorno desconocido dice que hace falta una versión más nueva.

El diálogo (`Scripts/FileDialog.cs`) es el del sistema y no para el programa (la cámara virtual sigue): comdlg32 en un
hilo propio en Windows, `osascript` en macOS, `zenity` o `kdialog` en Linux. Empieza en `Documentos/Matte Studio`.

Una escena publicada lleva una cuarta parte, `signature`: la firma Ed25519 (64 bytes) de los bytes exactos de
`manifest.json`, que hace la API al aceptarla; el manifiesto firmado lleva además `id`, `version`, `author` y
`published`. La firma se comprueba con las claves de `Assets/Community/Scripts/WorkshopKeys.cs` antes de leer nada:
si no es de una de ellas, el archivo no vale. Esos campos solo cuentan en un archivo firmado.

## Comunidad y Workshop

Código en `Assets/Community/`. El **Workshop** es una sección del estudio: la galería (**Explorar**: buscar, páginas,
miniaturas, **Instalar** / **Actualizar**, **Denunciar**), **Mis publicaciones** (estado de cada una y **Retirar**), la cuenta
arriba a la derecha (iniciar sesión con Google, cerrar sesión, borrar la cuenta) y **Recargar** en la barra, fuera de las
pestañas. Las escenas bajadas salen en la **Biblioteca** (filtro **Descargadas**) con **Actualizar** si hay versión nueva y
**Quitar**. En **Mis escenas**, cada una tiene **Publicar** (o **Actualizar** si ya se publicó): título, descripción, si se
deja remezclar; se manda a revisión y la API dice por qué no si no vale (422).

| Archivo | Qué hace |
|---|---|
| `Scripts/WorkshopApi.cs` | Las llamadas a la API (sin Unity: se prueba fuera). Reintenta en silencio 502/503/504 mientras Railway despierta; un POST primero despierta con `/health` y solo se repite con 502/503. |
| `Scripts/Workshop.cs` | El servicio: sesión, publicar, índice firmado, instalar, los mensajes de error. |
| `Scripts/GoogleSignIn.cs` | Inicio de sesión de escritorio: navegador del sistema, PKCE, vuelta a `127.0.0.1` en un puerto al azar. |
| `Scripts/WorkshopSession.cs` | La sesión de la API (1 hora), cifrada con DPAPI en Windows; en otros sistemas, solo en memoria. |
| `Scripts/WorkshopIndex.cs`, `Ed25519.cs`, `WorkshopKeys.cs` | El índice firmado (`GET /index`) y la verificación Ed25519 (RFC 8032, código propio). |
| `Scripts/CommunityScenes.cs` | Las instaladas, en `persistentDataPath/Community/<id>/`. Al abrir la Biblioteca o el Workshop se sincroniza con el índice: borra las retiradas y marca las que tienen versión nueva. |
| `Scripts/ControlMenu.Workshop.cs` | La sección Workshop del estudio y los diálogos (parte de `ControlMenu`). |

Una escena de Comunidad se enseña como las de "Mis escenas" (`SceneSwitcher.PlayUserScene`), comprobando otra vez la
firma y las piezas con el catálogo; no se edita.

### Lo que hay que configurar (solo el dueño)

1. **Clave del Workshop.** `bun run keygen` en la API da `SIGNING_KEY` (va en Railway, nunca aquí) y la "public key
   (for the app)": esa se pega en `WorkshopKeys.PublicKeys`. Sin ella el Workshop sale como "no configurado". Para
   cambiar de clave, se añade la nueva a la lista, se publica la app, se cambia la de la API y, más adelante, se quita
   la vieja. Las claves de prueba del corpus no van nunca ahí.
2. **Cliente OAuth de Google** (tipo "App de escritorio", pantalla de consentimiento con `openid` y `profile`). Se
   copia `Assets/Community/WorkshopOAuth.example.json` a `Assets/Community/Resources/WorkshopOAuth.json` y se rellena
   `clientId` y `clientSecret`. Esa carpeta está en `.gitignore`: no se sube. El mismo id de cliente va en
   `GOOGLE_CLIENT_IDS` de la API. Sin el archivo se puede ver e instalar, pero no iniciar sesión.
3. **Compilaciones de CI.** El job `player` del workflow de release escribe ese archivo antes de compilar, desde los
   secretos `WORKSHOP_GOOGLE_CLIENT_ID` y `WORKSHOP_GOOGLE_CLIENT_SECRET` del entorno `release` (ver
   `.github/SECRETS.md`). Google considera que el secreto de una app de escritorio no es confidencial (va dentro del
   ejecutable), pero no se sube al repositorio. Sin esos secretos la build sale igual, sin inicio de sesión.

### Pruebas

**Tools › Animated Background › Check Ed25519** (`Assets/Community/Editor/Ed25519Check.cs`) pasa los vectores de la
RFC 8032 y sus variantes rotas; el corpus (abajo) comprueba los `.matte` firmados con las claves de prueba y que las de
la app las rechazan.

## Catálogo

`Catalog/PieceCatalog.asset`, que hace el builder copiando objetos de las escenas de los fondos (sin los scripts que los
mueven solos, como el vaivén de las islas: en el editor una pieza solo se mueve con las animaciones que se le ponen; se
quedan los que la animan sin moverla, como el balanceo de plantas y algas o las luces que parpadean). **Los ids no se cambian ni se borran nunca**: las escenas
guardadas los usan. La categoría es lo que va antes de la `/` y sale como pestaña (solo texto, subrayada la elegida) en
el catálogo; debajo, las piezas de la categoría en una lista de dos columnas con barra de desplazamiento, cada una con su
miniatura y el nombre. Los nombres traducidos son las claves `piece.<id>` y `category.<categoría>` de la tabla UI
(`Editor/SceneEditorStrings.cs` añade las que falten).

Las miniaturas (`Scripts/PieceThumbnails.cs`) se hacen al abrir el editor, una pieza cada pocos fotogramas, con una
cámara propia que solo ve la capa 31 y está lejos de la escena: nada sale por la cámara virtual y no hay imágenes que
mantener. Primero encuadra la caja de las mallas y luego ajusta a lo que la pieza ocupa en la imagen (lo que sale igual
sobre negro que sobre blanco: no cuentan los halos ni lo muy transparente); las piezas muy altas enseñan la parte de
arriba.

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
| Casa | `home/plant`, `teacup`, `lamp` | Cozy Room |
| | `home/books` (fila larga), `books-short` (fila corta), `books-stack` (pila de tres): cada una con el pivote en el centro de su base | Cozy Room: `Shelf/Books/Lower`, `Upper`, `Stack` |

Además, 112 piezas descargadas para que se pueda montar cualquier escena: modelos **CC0 de Quaternius** (y la tele, de Kenney) de Poly Pizza,
todos del mismo estilo low-poly, en `Art/<Categoría>/` y con sus créditos en `Art/CREDITS.md`. Amplían árboles,
plantas, rocas, cielo (nubes y planetas), ciudad (casas, edificios, coches, farolas…), mar (peces) y casa (plantas,
alfombras, tele…), y añaden cuatro categorías: **Muebles** (`furniture/…`), **Luces** (`lights/…`: lámparas, velas,
hoguera, antorcha), **Construcción** (`build/…`: paredes, suelos, puertas, ventanas, columnas, vallas, escaleras) y
**Animales** (`animals/…`). Su lista (ids, modelo, nombres en los cuatro idiomas y tamaño real) es
`Tools/CatalogImport/pieces.py`; ese README explica cómo añadir más. No se modelan: solo se convierten y se escalan.

## Corpus de pruebas y catalog.json

`tests/matte-corpus/` (en la raíz del repositorio) tiene archivos `.matte` buenos y malos y, en `expected.json`, lo que
tiene que decir cada uno (`ok`, `invalid`, `too_big` o `newer`). Los pasan la app y la API del Workshop: si no opinan
igual sobre un archivo, falla. En Unity: **Tools › Animated Background › Check matte corpus**
(`Editor/MatteCorpusCheck.cs`), o en batchmode con `-executeMethod MatteCorpusCheck.RunFromCommandLine`. Si cambia una
regla del formato, cambia a la vez en el código, en `tests/matte-corpus/generate.py` y en la API.

`catalog/catalog.json` es lo que la API necesita para validar una escena sin Unity (topes, entornos, ids de las piezas y
animaciones con sus ajustes). Lo escribe **Tools › Animated Background › Export catalog.json**
(`Editor/CatalogJsonExporter.cs`) desde el catálogo y las constantes del código: hay que exportarlo y subirlo cada vez
que cambien las piezas, las animaciones o un tope.

## Lo que falta (siguientes iteraciones)

Presupuesto de rendimiento (coste por pieza), otros entornos además del atardecer, abrir un `.matte` con doble clic,
remezclar una escena de Comunidad (la API ya acepta `remixOf`).
