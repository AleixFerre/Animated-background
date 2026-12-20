# CutoutLab: comparar redes de recorte

Escena de pruebas del Editor (`Assets/Scenes/CutoutLab.unity`, fuera de la lista de build) para elegir
la red que recorta a la persona. Pasa el mismo fotograma por cuatro redes y las enseña a la vez:

| # | Red | Licencia | Qué hace |
|---|-----|----------|----------|
| 1 | MediaPipe Selfie apaisada (la actual) | Apache 2.0 | segmentación a 256×144 + borde afinado con la imagen |
| 2 | Robust Video Matting, MobileNetV3 | **GPL-3.0** | matting de vídeo: alfa con pelo, recuerda los fotogramas anteriores |
| 3 | MODNet, versión webcam | Apache 2.0 | matting a 512×288, fotograma a fotograma |
| 4 | MediaPipe Selfie Multiclass | Apache 2.0 | segmentación a 256×256 en 6 clases (pelo, cara, ropa…) |

RVM es GPL-3.0: si se elige, Matte Studio entero tendría que distribuirse como GPL.

Una segunda escena, `Assets/Scenes/CutoutLabModnetRvm.unity`, compara RVM con **MODNet mejorado** y con
MODNet tal cual. El MODNet mejorado tiene cuatro interruptores en el hueco libre de la cuadrícula:

- **Resolución 896×512**: el lado corto a 512, el tamaño para el que se hizo MODNet (más detalle en manos; más GPU).
- **Estabilizar según el movimiento**: el recorte cambia al momento donde la imagen cambia de color (algo
  se mueve) o donde la red dice lo mismo nuevo dos fotogramas seguidos; donde la red cambia de opinión de
  un fotograma al siguiente (una silla detrás que parpadea), solo poco a poco.
- **Limpiar semitransparentes**: curva en el alfa (de 0,15 a 0,85).
- **Combinar con MediaPipe**: solo deja lo que tiene a la persona de la red actual cerca.

## Preparar los modelos

Los modelos 2–4 no están en el repositorio: van en `Assets/CutoutLab/Models/` (en `.gitignore`).
`Tools/PersonSegmentation/prepare_comparison_models.py` los deja listos (también MODNet a 896×512) a partir de los originales
(enlaces en el propio script) y comprueba cada uno con onnxruntime antes de escribirlo.

## Uso

1. Abrir `Assets/Scenes/CutoutLab.unity` o `CutoutLabModnetRvm.unity` (se regeneran con *Tools › Animated Background › Build Cutout Lab Scenes*) y darle a Play.
2. Arriba: la fuente (persona de prueba o una webcam), qué hay detrás de la persona de prueba, si se mueve y la vista.
   - **Detrás**: una pared lisa o una foto de una habitación de verdad llena de cosas (despacho, mesa con
     silla, dormitorio, salón; `Assets/CutoutLab/Backdrops`, ver más abajo).
   - **Mover** (activado): la persona va despacio a un lado y a otro, se acerca y se aleja y sube y baja un
     poco, como alguien que se recoloca en la silla. Así se ve si un recorte se queda atrás o deja estela.
   Vistas:
   - **Escena**: la persona sobre un fondo de Matte Studio (sin la iluminación del programa).
   - **Máscara**: el alfa en blanco y negro (lo mejor para ver el pelo y los bordes).
   - **Verde** y **Ajedrez**: sobre un color plano o un damero.
   - **Error** (solo con la persona de prueba): rojo donde deja fondo, azul donde se come a la persona.
3. Clic en un recuadro para verlo grande; clic o Esc para volver a los cuatro.

Cada recuadro da los milisegundos de GPU de esa red. Con la persona de prueba se conoce el recorte
exacto y salen también estos números:

- **IoU**: intersección / unión de las zonas con alfa > 0,5 (1 = perfecto).
- **error**: error medio del alfa en toda la imagen.
- **borde**: el mismo error en una franja de ±5 píxeles alrededor del contorno.
- **parpadeo**: cuánto cambia el borde de una medida a la siguiente, solo con la persona quieta ("Mover" desactivado).

## Fondos

`Assets/CutoutLab/Backdrops/*.jpg` son vistas planas de 1280×720, como las vería una webcam, sacadas de
fotos de 360° de interiores de [Poly Haven](https://polyhaven.com) (CC0) por
`Tools/PersonSegmentation/make_lab_backdrops.py` (ángulos y fotos en el propio script):

| Fondo | Foto de Poly Haven | Autor |
|-------|--------------------|-------|
| Despacho (`Office`) | [Poly Haven Studio](https://polyhaven.com/a/poly_haven_studio) | Greg Zaal |
| Mesa (`OfficeDesk`) | [Poly Haven Studio](https://polyhaven.com/a/poly_haven_studio) | Greg Zaal |
| Dormitorio (`Bedroom`) | [Lythwood Room](https://polyhaven.com/a/lythwood_room) | Greg Zaal |
| Salón (`LivingRoom`) | [Reading Room](https://polyhaven.com/a/reading_room) | Greg Zaal |

Mientras la escena está abierta, `PersonCompositor` está apagado y no abre la cámara del menú.
La webcam solo se abre al elegirla arriba.
