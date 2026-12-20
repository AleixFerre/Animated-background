using System;
using UnityEngine;

/// <summary>
/// Las animaciones del catálogo: movimientos sutiles ya hechos que se añaden a cualquier pieza de una escena del
/// editor (como mucho <see cref="MaxPerPiece"/>). Una escena solo guarda el id y los ajustes de cada una
/// (<see cref="SceneAnim"/>); lo que se ejecuta es este código, que viene con Matte Studio.
///
/// Dependen solo del tiempo y de sus ajustes (nada de física ni de azar), así que el editor, la miniatura y la
/// llamada muestran lo mismo. Todo es relativo a la pieza: los ejes son los suyos (gírala para cambiar hacia
/// dónde se mueve) y las distancias, en metros aunque la pieza esté escalada.
///
/// Como los ids de las piezas, <b>un id o un nombre de ajuste no se cambia ni se borra nunca</b>: las escenas
/// guardadas los usan. Los nombres traducidos son las claves "anim.&lt;id&gt;" y "anim.param.&lt;ajuste&gt;" de la
/// tabla UI (SceneEditor/Editor/SceneEditorStrings.cs).
/// </summary>
// Solo una tabla fija: no hay estado que limpiar.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class PieceAnimations
{
    public const int MaxPerPiece = 3;

    public sealed class Param
    {
        public readonly string name;
        public readonly float min, max, initial;
        /// <summary>Decimales con los que se guarda (y el paso de la barra).</summary>
        public readonly int decimals;
        /// <summary>Unidad para enseñar ("m", "s", "°"…), sin traducir.</summary>
        public readonly string unit;

        public Param(string name, float min, float max, float initial, int decimals, string unit = "")
        {
            this.name = name;
            this.min = min;
            this.max = max;
            this.initial = initial;
            this.decimals = decimals;
            this.unit = unit;
        }

        public float Clamp(float value) =>
            (float)Math.Round(Mathf.Clamp(value, min, max), decimals, MidpointRounding.AwayFromZero);
    }

    public sealed class Kind
    {
        public readonly string id, name;
        public readonly Param[] parameters;

        public Kind(string id, string name, params Param[] parameters)
        {
            this.id = id;
            this.name = name;
            this.parameters = parameters;
        }

        public int IndexOf(string param) => Array.FindIndex(parameters, p => p.name == param);
    }

    // El desfase (0..1 de una vuelta) separa piezas iguales para que no se muevan a la vez; al añadir una
    // animación se elige al azar (y se guarda: luego siempre es el mismo).
    static Param Phase() => new("phase", 0f, 1f, 0f, 2);
    static Param Period(float min, float max, float initial) => new("period", min, max, initial, 1, "s");

    /// <summary>Todas, en el orden en que salen en el editor.</summary>
    public static readonly Kind[] All =
    {
        new("anim/float", "Float", new Param("height", 0f, 10f, 0.5f, 2, "m"), Period(1f, 60f, 6f), Phase()),
        new("anim/sway", "Sway", new Param("angle", 0f, 45f, 4f, 1, "°"), Period(0.5f, 60f, 4f), Phase()),
        new("anim/spin", "Spin", new Param("speed", -180f, 180f, 10f, 1, "°/s")),
        new("anim/pulse", "Pulse", new Param("amount", 0f, 0.5f, 0.08f, 2), Period(0.2f, 60f, 2f), Phase()),
        new("anim/drift", "Drift", new Param("x", -50f, 50f, 5f, 1, "m"), new Param("y", -50f, 50f, 0f, 1, "m"),
            new Param("z", -50f, 50f, 0f, 1, "m"), Period(1f, 120f, 12f), Phase()),
        // No mueve nada: enciende una luz puntual en la pieza (lámparas, velas, hogueras…). Ver LightAt.
        new("anim/light", "Light", new Param("intensity", 0f, 20f, 2f, 1), new Param("range", 0.5f, 100f, 6f, 1, "m"),
            new Param("temperature", 1000f, 12000f, 2700f, 0, "K"), new Param("flicker", 0f, 1f, 0f, 2), Phase()),
    };

    public static Kind Find(string id) => Array.Find(All, k => k.id == id);

    /// <summary>Nombre para enseñar, en el idioma elegido.</summary>
    public static string DisplayName(Kind kind) => UiText.TryGet("anim." + kind.id, out var text) ? text : kind.name;

    public static string ParamName(Param param) => UiText.TryGet("anim.param." + param.name, out var text) ? text : param.name;

    /// <summary>Una animación nueva de ese tipo con sus valores de partida y un desfase al azar.</summary>
    public static SceneAnim Create(Kind kind)
    {
        var anim = new SceneAnim { id = kind.id, values = new float[kind.parameters.Length] };
        for (int i = 0; i < kind.parameters.Length; i++)
        {
            var param = kind.parameters[i];
            anim.values[i] = param.Clamp(param.name == "phase" ? UnityEngine.Random.value : param.initial);
        }
        return anim;
    }

    /// <summary>
    /// Suma el efecto de una animación en el instante <paramref name="time"/> (segundos): desplazamiento en
    /// metros por los ejes de la pieza, giro y factor de tamaño.
    /// </summary>
    public static void Evaluate(SceneAnim anim, double time, ref Vector3 offset, ref Quaternion rotation, ref float scale)
    {
        var v = anim.values;
        switch (anim.id)
        {
            case "anim/float":
                offset.y += Wave(time, v[1], v[2]) * v[0];
                break;
            case "anim/sway":
                rotation *= Quaternion.Euler(0f, 0f, Wave(time, v[1], v[2]) * v[0]);
                break;
            case "anim/spin":
                rotation *= Quaternion.Euler(0f, (float)(time * v[0] % 360.0), 0f);
                break;
            case "anim/pulse":
                scale *= 1f + Wave(time, v[1], v[2]) * v[0];
                break;
            case "anim/drift":
                offset += new Vector3(v[0], v[1], v[2]) * Wave(time, v[3], v[4]);
                break;
        }
    }

    /// <summary>
    /// La luz de una animación "anim/light" en el instante <paramref name="time"/>: intensidad, alcance en metros y
    /// color (de su temperatura en kelvin). Con <paramref name="still"/> (animaciones en pausa) no parpadea.
    /// </summary>
    public static void LightAt(SceneAnim anim, double time, bool still, out float intensity, out float range, out Color color)
    {
        var v = anim.values;
        intensity = v[0];
        range = v[1];
        color = Mathf.CorrelatedColorTemperatureToRGB(v[2]);
        if (still || v[3] <= 0f) return;
        // Parpadeo de llama: tres senos que no se repiten a la vez, de -1 a 1, desplazados por el desfase.
        double t = time + v[4] * 100.0;
        float n = (float)((Math.Sin(t * 7.3) + 0.5 * Math.Sin(t * 13.1 + 1.7) + 0.25 * Math.Sin(t * 23.9 + 4.1)) / 1.75);
        intensity *= 1f - v[3] * 0.35f * (1f + n);
    }

    // Seno de ese periodo y desfase, de -1 a 1. En double: el tiempo crece durante horas de llamada.
    static float Wave(double time, float period, float phase) =>
        (float)Math.Sin(2.0 * Math.PI * (time / Math.Max(period, 0.01) + phase));
}

/// <summary>Una animación del catálogo en una pieza: su id y un valor por cada ajuste de su <see cref="PieceAnimations.Kind"/>.</summary>
public sealed class SceneAnim
{
    public string id;
    /// <summary>En el orden de <see cref="PieceAnimations.Kind.parameters"/>.</summary>
    public float[] values;

    public PieceAnimations.Kind Kind => PieceAnimations.Find(id);

    public SceneAnim Clone() => new() { id = id, values = (float[])values.Clone() };
}
