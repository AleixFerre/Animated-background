using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Las claves públicas del Workshop: con ellas la app comprueba la firma de cada .matte publicado y la del índice
/// (<see cref="WorkshopIndex"/>). La clave privada solo la tiene la API (la variable SIGNING_KEY de Railway).
///
/// CÓMO SE RELLENA (una vez, y cada vez que se cambie de clave):
///   1. En el repositorio de la API: <c>bun run keygen</c>. Imprime tres líneas:
///        SIGNING_KEY=…                     la privada: solo a las variables de Railway; nunca aquí ni en git
///        public key (for the app): …       44 caracteres en base64: esta va abajo, en <see cref="PublicKeys"/>
///        key id: …                         16 caracteres hexadecimales: solo para reconocerla
///   2. Pega la línea "public key (for the app)" entre comillas en <see cref="PublicKeys"/>.
///   3. Para cambiar de clave sin romper las apps ya instaladas: añade la nueva, publica una versión de la app,
///      espera a que la gente actualice y solo entonces cambia SIGNING_KEY en Railway y quita la vieja de aquí.
///
/// Mientras la lista esté vacía, la app no acepta nada firmado: ni descargas del Workshop ni .matte firmados
/// abiertos con "Importar" (los .matte sin firma, los de toda la vida, siguen abriéndose).
///
/// Las claves de tests/matte-corpus/signed/test-keys.json son de PRUEBA (cualquiera puede firmar con ellas):
/// no se ponen nunca aquí. Solo las usa MatteCorpusCheck, que además comprueba que la app las rechaza.
/// </summary>
public static class WorkshopKeys
{
    // ↓↓↓ AQUÍ: la "public key (for the app)" de `bun run keygen`, en base64. Sin claves, no se acepta nada firmado.
    static readonly string[] PublicKeys =
    {
        "LK6OQAIsP0+pT0mtT8CL0XDZeOZEdkfSSzAVVCNaZug=", // key id cc9eb5867f770a3a (diciembre de 2026)
    };

    static IReadOnlyList<byte[]> _trusted;

    /// <summary>Las claves de <see cref="PublicKeys"/> (32 bytes cada una). Las que no son base64 de 32 bytes se
    /// ignoran.</summary>
    public static IReadOnlyList<byte[]> Trusted => _trusted ??= Decode(PublicKeys);

    /// <summary>Hay al menos una clave: el Workshop se puede usar.</summary>
    public static bool Configured => Trusted.Count > 0;

    /// <summary>Ninguna clave: para abrir un .matte sin aceptar firmas.</summary>
    public static readonly IReadOnlyList<byte[]> None = Array.Empty<byte[]>();

    public static IReadOnlyList<byte[]> Decode(IEnumerable<string> base64Keys)
    {
        var keys = new List<byte[]>();
        foreach (var text in base64Keys)
        {
            try
            {
                var raw = Convert.FromBase64String(text.Trim());
                if (raw.Length == Ed25519.PublicKeySize) keys.Add(raw);
            }
            catch (FormatException)
            {
                // No es una clave: se ignora.
            }
        }
        return keys;
    }

    /// <summary>El id de una clave, como lo da la API (signing.ts, keyIdOf): los 16 primeros caracteres
    /// hexadecimales del SHA-256 de sus 32 bytes.</summary>
    public static string KeyId(byte[] publicKey)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(publicKey);
        var text = new StringBuilder(16);
        for (int i = 0; i < 8; i++) text.Append(hash[i].ToString("x2"));
        return text.ToString();
    }

    /// <summary>True si la firma es de alguna de esas claves.</summary>
    public static bool Verify(IReadOnlyList<byte[]> keys, byte[] message, byte[] signature)
    {
        if (keys == null) return false;
        foreach (var key in keys)
            if (Ed25519.Verify(key, message, signature)) return true;
        return false;
    }
}
