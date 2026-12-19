# Créditos de los assets — Floating Islands

Las islas (`Islands/Island_Big.fbx`, `Island_Right.fbx`, `Island_Top.fbx`, `IslandDebris.fbx`) son obra propia:
las genera por código `Tools/FloatingIslandsKit` en Blender, sin partir de ningún modelo de terceros.

El resto de modelos se descargaron de [Poly Pizza](https://poly.pizza) en glTF y se convirtieron a FBX con Blender
(sin cambiar la forma salvo lo indicado). Los materiales originales no se usan: el builder los reasigna a los
materiales URP de `Materials/` con la paleta de la escena. Los árboles y arbustos conservan sus texturas
(extraídas del glTF a `Trees/Textures/`).

| Archivo | Asset original | Autor | Fuente | Licencia | Cambios |
|---|---|---|---|---|---|
| `Trees/Pine_1..3.fbx` | Pine (Stylized Nature MegaKit) | Quaternius | https://poly.pizza/m/79gmlLnweB, https://poly.pizza/m/Zt62gceKXZ, https://poly.pizza/m/699sFuLCN2 | CC0 1.0 | Un FBX por pino; base del tronco en el origen, altura 1. |
| `Trees/Textures/LeavesPine.png` | Textura de hojas de pino de los modelos anteriores | Quaternius | (las mismas) | CC0 1.0 | Recoloreada a los verdes de la escena. |
| `Trees/Bush_Flowers.fbx` | Bush with Flowers (Stylized Nature MegaKit) | Quaternius | https://poly.pizza/m/U1ymDy8tbY | CC0 1.0 | Base en el origen, altura 1. |
| `Trees/Bush_Round.fbx` | Bushes (Stylized Nature MegaKit) | Quaternius | https://poly.pizza/m/J2h3HrO356 | CC0 1.0 | Solo la pieza `Bush`; base en el origen, altura 1. |
| `Trees/Textures/Bark.png`, `Bark_Normal.png`, `Flowers.png` | Texturas de los modelos anteriores | Quaternius | (las mismas) | CC0 1.0 | Sin cambios. |
| `Trees/Textures/LeavesLight.png`, `LeavesDark.png` | Texturas de hojas de los modelos anteriores | Quaternius | (las mismas) | CC0 1.0 | Recoloreadas a los verdes pastel de la escena (#8fd38c y #4f9f74), conservando el sombreado y el alfa. |
| `Animals/Whale.fbx` | Whale | Quaternius | https://poly.pizza/m/JGFwp6xWgk | CC0 1.0 | Conserva el esqueleto en pose de reposo, sin el ciclo `Swim` (la anima `IslandsWhaleGlide`); un solo material, largo 1. |
| `Animals/Seagull.fbx` | Flying seagull | Poly by Google | https://poly.pizza/m/6Tpj_vcWP3f | [CC-BY 3.0](https://creativecommons.org/licenses/by/3.0/) | Separado en `Body`, alas interiores `Wing_A/B` (pivote en el hombro) y exteriores `Tip_A/B` (pivote en la muñeca), alas bajadas a horizontal, sin textura, largo 1. |

Atribución CC-BY: "Flying seagull" by Poly by Google, via Poly Pizza, licensed under CC-BY 3.0.
