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
- **Estabilizar según el movimiento**: donde la imagen no cambia, el recorte solo cambia poco a poco (una
  silla quieta no parpadea); donde cambia (una mano moviéndose), al momento.
- **Limpiar semitransparentes**: curva en el alfa (de 0,15 a 0,85).
- **Combinar con MediaPipe**: solo deja lo que tiene a la persona de la red actual cerca.

## Preparar los modelos

Los modelos 2–4 no están en el repositorio: van en `Assets/CutoutLab/Models/` (en `.gitignore`).
`Tools/PersonSegmentation/prepare_comparison_models.py` los deja listos (también MODNet a 896×512) a partir de los originales
(enlaces en el propio script) y comprueba cada uno con onnxruntime antes de escribirlo.

## Uso

1. Abrir `Assets/Scenes/CutoutLab.unity` o `CutoutLabModnetRvm.unity` (se regeneran con *Tools › Animated Background › Build Cutout Lab Scenes*) y darle a Play.
2. Arriba: la fuente (persona de prueba o una webcam), qué hay detrás de la persona de prueba y la vista:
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
- **parpadeo**: cuánto cambia el borde de una medida a la siguiente con la imagen quieta.

Mientras la escena está abierta, `PersonCompositor` está apagado y no abre la cámara del menú.
La webcam solo se abre al elegirla arriba.
