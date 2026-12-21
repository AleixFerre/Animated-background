using System;
using System.Numerics;
using System.Security.Cryptography;

/// <summary>
/// Comprobar firmas Ed25519 (RFC 8032, apartado 5.1.7): las de los .matte publicados en el Workshop y la del
/// índice (<see cref="WorkshopIndex"/>). Solo comprueba; firmar lo hace la API con su clave privada, que la app
/// no tiene nunca. El Mono de Unity no trae Ed25519, así que va escrito aquí, siguiendo el RFC paso a paso, con
/// <see cref="BigInteger"/> y SHA-512 de .NET. No es de tiempo constante, y no hace falta: solo maneja datos
/// públicos (la clave pública, el mensaje y la firma). Probado con los vectores del RFC 8032 (apartado 7.1) en
/// Tools › Animated Background › Check Ed25519 (Assets/Community/Editor/Ed25519Check.cs).
///
/// Como la API (OpenSSL, de Node/Bun): la firma vale si S &lt; L y la codificación de [S]B − [k]A es,
/// byte a byte, la R de la firma. La clave pública tiene que decodificarse como punto de la curva.
/// </summary>
public static class Ed25519
{
    public const int PublicKeySize = 32, SignatureSize = 64;

    static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
    static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");
    static readonly BigInteger D = Mod(-121665 * Inverse(121666));
    static readonly BigInteger SqrtM1 = BigInteger.ModPow(2, (P - 1) / 4, P);
    static readonly Point Base = BasePoint();

    /// <summary>True si <paramref name="signature"/> es la firma de <paramref name="message"/> con esa clave
    /// pública (32 bytes). Cualquier cosa rara (tamaños, puntos que no son de la curva…) es false; no lanza.</summary>
    public static bool Verify(byte[] publicKey, byte[] message, byte[] signature)
    {
        if (publicKey == null || message == null || signature == null) return false;
        if (publicKey.Length != PublicKeySize || signature.Length != SignatureSize) return false;
        if (!TryDecode(publicKey, out var a)) return false;

        var r = new byte[32];
        Array.Copy(signature, 0, r, 0, 32);
        var s = FromLittleEndian(signature, 32, 32);
        if (s >= L) return false;

        BigInteger k;
        using (var sha = SHA512.Create())
        {
            var input = new byte[32 + 32 + message.Length];
            Array.Copy(r, 0, input, 0, 32);
            Array.Copy(publicKey, 0, input, 32, 32);
            Array.Copy(message, 0, input, 64, message.Length);
            k = FromLittleEndian(sha.ComputeHash(input), 0, 64) % L;
        }

        // [S]B − [k]A tiene que dar justo R.
        var check = Add(Multiply(s, Base), Multiply(k, Negate(a)));
        var encoded = Encode(check);
        int diff = 0;
        for (int i = 0; i < 32; i++) diff |= encoded[i] ^ r[i];
        return diff == 0;
    }

    // ---------- la curva: coordenadas extendidas (X, Y, Z, T), x = X/Z, y = Y/Z, x·y = T/Z ----------

    readonly struct Point
    {
        public readonly BigInteger X, Y, Z, T;

        public Point(BigInteger x, BigInteger y, BigInteger z, BigInteger t)
        {
            X = x;
            Y = y;
            Z = z;
            T = t;
        }
    }

    static readonly Point Identity = new(0, 1, 1, 0);

    static BigInteger Mod(BigInteger value)
    {
        var result = value % P;
        return result.Sign < 0 ? result + P : result;
    }

    static BigInteger Inverse(BigInteger value) => BigInteger.ModPow(Mod(value), P - 2, P);

    // RFC 8032, 5.1.4: la suma (sirve también para doblar).
    static Point Add(Point p, Point q)
    {
        var a = Mod((p.Y - p.X) * (q.Y - q.X));
        var b = Mod((p.Y + p.X) * (q.Y + q.X));
        var c = Mod(p.T * 2 * D * q.T);
        var d = Mod(p.Z * 2 * q.Z);
        var e = b - a;
        var f = d - c;
        var g = d + c;
        var h = b + a;
        return new Point(Mod(e * f), Mod(g * h), Mod(f * g), Mod(e * h));
    }

    static Point Negate(Point p) => new(Mod(-p.X), p.Y, p.Z, Mod(-p.T));

    static Point Multiply(BigInteger scalar, Point point)
    {
        var result = Identity;
        while (scalar.Sign > 0)
        {
            if (!scalar.IsEven) result = Add(result, point);
            point = Add(point, point);
            scalar >>= 1;
        }
        return result;
    }

    static byte[] Encode(Point p)
    {
        var zi = Inverse(p.Z);
        var x = Mod(p.X * zi);
        var y = Mod(p.Y * zi);
        var bytes = ToLittleEndian(y);
        if (!x.IsEven) bytes[31] |= 0x80;
        return bytes;
    }

    // RFC 8032, 5.1.3. False si no es un punto de la curva (o la y no es canónica).
    static bool TryDecode(byte[] data, out Point point)
    {
        point = default;
        var copy = (byte[])data.Clone();
        int sign = copy[31] >> 7;
        copy[31] &= 0x7F;
        var y = FromLittleEndian(copy, 0, 32);
        if (y >= P) return false;
        if (!RecoverX(y, sign, out var x)) return false;
        point = new Point(x, y, 1, Mod(x * y));
        return true;
    }

    static bool RecoverX(BigInteger y, int sign, out BigInteger x)
    {
        var y2 = Mod(y * y);
        var x2 = Mod((y2 - 1) * Inverse(D * y2 + 1));
        if (x2.IsZero)
        {
            x = BigInteger.Zero;
            return sign == 0;
        }
        x = BigInteger.ModPow(x2, (P + 3) / 8, P);
        if (Mod(x * x - x2) != 0)
        {
            x = Mod(x * SqrtM1);
            if (Mod(x * x - x2) != 0) return false;
        }
        if ((int)(x % 2) != sign) x = P - x;
        return true;
    }

    static Point BasePoint()
    {
        var y = Mod(4 * Inverse(5));
        RecoverX(y, 0, out var x);
        return new Point(x, y, 1, Mod(x * y));
    }

    // Enteros sin signo en little-endian (BigInteger los quiere en complemento a dos: un 0 de más al final).
    static BigInteger FromLittleEndian(byte[] data, int offset, int count)
    {
        var bytes = new byte[count + 1];
        Array.Copy(data, offset, bytes, 0, count);
        return new BigInteger(bytes);
    }

    static byte[] ToLittleEndian(BigInteger value)
    {
        var raw = value.ToByteArray();
        var bytes = new byte[32];
        Array.Copy(raw, 0, bytes, 0, Math.Min(raw.Length, 32));
        return bytes;
    }
}
