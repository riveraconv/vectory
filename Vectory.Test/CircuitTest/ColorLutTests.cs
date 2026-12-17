using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Vectory.Test.CircuitTest;

// LUT de etalonaje del repo (spec docs/circuito-atmosfera.md, 5.1 y 10.6): las tiras de circuits/ambience/lut/ que genera
// tools/make_atmosphere_luts.py, con el muestreo centrado de Godot, y su importación como Texture3D. Las PNG se leen con un
// lector mínimo (8 bits, RGB o RGBA, sin entrelazado), sin dependencias nuevas. Que el JSON de la maqueta dé las 5 LUT
// píxel a píxel lo comprueba Texter con Python
public class ColorLutTests
{
    private const int N = 32;

    public static IEnumerable<object[]> Luts() => new[]
    {
        "lut_neutral.png", "lut_n1_clear_night.png", "lut_n2_rain_night.png", "lut_d1_amber_haze.png",
        "lut_d2_clear_day.png", "lut_d3_sunset.png"
    }.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Luts))]
    public void Strip_Is1024By32(string name)
    {
        Png png = Png.Read(LutPath(name));

        Assert.Equal(N * N, png.Width);
        Assert.Equal(N, png.Height);
    }

    // La neutra en el texel k vale round((k + 0,5) / 32 × 255): rojo en horizontal dentro del corte, verde en vertical
    // (0 arriba) y azul por corte
    [Fact]
    public void Neutral_IsIdentityAtTexelCenters()
    {
        Png png = Png.Read(LutPath("lut_neutral.png"));

        for (int b = 0; b < N; b++)
            for (int g = 0; g < N; g++)
                for (int r = 0; r < N; r++)
                {
                    (byte pr, byte pg, byte pb) = png.Pixel(b * N + r, g);
                    Assert.Equal(Centered(r), pr);
                    Assert.Equal(Centered(g), pg);
                    Assert.Equal(Centered(b), pb);
                }
    }

    // Importada como Texture3D de 32 cortes en horizontal, sin pérdidas y sin mipmaps
    [Theory]
    [MemberData(nameof(Luts))]
    public void Import_Texture3DLosslessNoMipmaps(string name)
    {
        string text = File.ReadAllText(LutPath(name) + ".import");

        Assert.Equal("3d_texture", Value(text, "importer"));
        Assert.Equal("CompressedTexture3D", Value(text, "type"));
        Assert.Equal("0", Value(text, "compress/mode"));
        Assert.Equal("false", Value(text, "mipmaps/generate"));
        Assert.Equal("32", Value(text, "slices/horizontal"));
        Assert.Equal("1", Value(text, "slices/vertical"));
    }

    private static byte Centered(int k) => (byte)Math.Round((k + 0.5) / N * 255.0, MidpointRounding.ToEven);

    private static string Value(string text, string key)
    {
        Match m = Regex.Match(text, $"^{Regex.Escape(key)}=\"?([^\"\\r\\n]*)\"?\\s*$", RegexOptions.Multiline);
        Assert.True(m.Success, key);
        return m.Groups[1].Value;
    }

    private static string LutPath(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "project.godot")))
            dir = dir.Parent;
        string root = dir?.FullName ?? throw new DirectoryNotFoundException("No se encuentra project.godot");
        string path = Path.Combine(root, "circuits", "ambience", "lut", name);
        Assert.True(File.Exists(path), path);
        return path;
    }

    // Lector mínimo de PNG: 8 bits por canal, color 2 (RGB) o 6 (RGBA), sin entrelazado; los cinco filtros por fila
    private sealed class Png
    {
        public int Width { get; private init; }
        public int Height { get; private init; }
        private int _channels;
        private byte[] _pixels = Array.Empty<byte>();

        public (byte R, byte G, byte B) Pixel(int x, int y)
        {
            int i = (y * Width + x) * _channels;
            return (_pixels[i], _pixels[i + 1], _pixels[i + 2]);
        }

        public static Png Read(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
            Assert.True(file.AsSpan(0, 8).SequenceEqual(signature), "firma PNG");

            int width = 0, height = 0, channels = 0;
            using var idat = new MemoryStream();
            int pos = 8;
            while (pos + 8 <= file.Length)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(pos, 4));
                string type = Encoding.ASCII.GetString(file, pos + 4, 4);
                ReadOnlySpan<byte> data = file.AsSpan(pos + 8, length);
                if (type == "IHDR")
                {
                    width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(0, 4));
                    height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(4, 4));
                    Assert.Equal(8, data[8]);           // bits por canal
                    Assert.True(data[9] == 2 || data[9] == 6, "tipo de color");
                    Assert.Equal(0, data[12]);          // sin entrelazado
                    channels = data[9] == 2 ? 3 : 4;
                }
                else if (type == "IDAT")
                    idat.Write(data);
                else if (type == "IEND")
                    break;
                pos += 12 + length;
            }
            Assert.True(width > 0 && height > 0, "IHDR");

            idat.Position = 0;
            using var z = new ZLibStream(idat, CompressionMode.Decompress);
            using var raw = new MemoryStream();
            z.CopyTo(raw);
            byte[] rows = raw.ToArray();

            int stride = width * channels;
            Assert.Equal(height * (stride + 1), rows.Length);
            var pixels = new byte[height * stride];
            for (int y = 0; y < height; y++)
            {
                byte filter = rows[y * (stride + 1)];
                int src = y * (stride + 1) + 1;
                int dst = y * stride;
                for (int i = 0; i < stride; i++)
                {
                    int a = i >= channels ? pixels[dst + i - channels] : 0;
                    int b = y > 0 ? pixels[dst + i - stride] : 0;
                    int c = i >= channels && y > 0 ? pixels[dst + i - channels - stride] : 0;
                    int x = rows[src + i];
                    pixels[dst + i] = filter switch
                    {
                        0 => (byte)x,
                        1 => (byte)(x + a),
                        2 => (byte)(x + b),
                        3 => (byte)(x + ((a + b) >> 1)),
                        4 => (byte)(x + Paeth(a, b, c)),
                        _ => throw new InvalidDataException($"Filtro PNG {filter}")
                    };
                }
            }
            return new Png { Width = width, Height = height, _channels = channels, _pixels = pixels };
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }
}
