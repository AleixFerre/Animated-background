# Persona de prueba

`Assets/Shared/Resources/TestPerson.png` es la "Persona de prueba" de la sección Cámara del
estudio, una opción más junto a las cámaras (ver `PersonCompositor`): un dibujo en color de una persona
mirando a la cámara, encuadrado como una webcam, sobre verde puro. El programa saca su alfa del verde, la
pone delante de una pared (con ruido de sensor) y la pasa por el mismo recorte que la webcam
(`PersonSegmenter`). En el Editor, Play empieza siempre con ella. Con el alfa del verde como referencia,
Tools › Animated Background › Prueba numérica del recorte mide la calidad del recorte sobre varios fondos
(`PersonSegmentationTest`).

El dibujo es `TestPerson.svg`: un avatar de **Avataaars**, de Pablo Stanley (https://avataaars.com/,
"free for personal and commercial use"), sacado de la versión de DiceBear con estas opciones:

    https://api.dicebear.com/9.x/avataaars/svg?accessoriesProbability=0&facialHairProbability=0&mouth=smile
      &eyes=default&eyebrows=defaultNatural&top=shortFlat&hairColor=4a312c&skinColor=edb98a
      &clothing=shirtCrewNeck&clothesColor=5199e4&seed=a

Ningún color puede tirar a verde (se recortaría con el fondo).

Para volver a hacer el PNG (lo dibuja Edge o Chrome sin ventana):

    python Tools/TestPerson/render_test_person.py

El tamaño importa: a 800 px de alto, la red del recorte (RVM) lo reconoce como a una persona de verdad
(IoU > 0,99 sobre paredes claras, grises y oscuras); más grande, con la cabeza de dibujo enorme, duda y lo
deja a medias.
