using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>What the model keeps can't be read (damaged, another Jega's); the message says why. A FormatException, so
/// every reader that takes a bad part catches it; Log.Caught says it as one line, any other FormatException as a fault.</summary>
public sealed class StoredDataException(string message, Exception? inner = null) : FormatException(message, inner);

/// <summary>One stored part as the model has it: its $Bytes (StoredBytes).</summary>
public sealed record Kept(IReadOnlyList<byte>? Bytes)
{
    /// <summary>The part, or null when the model has no bytes of it.</summary>
    public static Kept? Of(IReadOnlyList<byte>? bytes) => bytes is { Count: > 0 } ? new Kept(bytes) : null;

    /// <summary>True when there are no bytes.</summary>
    public bool None => Bytes is not { Count: > 0 };

    /// <summary>What it weighs in the model.</summary>
    public long Size => Bytes?.Count ?? 0;
}

/// <summary>What the model keeps of a site, the four parts as they are kept (null: not kept).</summary>
public sealed record StoredSite(Kept? Surroundings, Kept? Terrain, Kept? Context, Kept? Facts)
{
    /// <summary>Whether the stored part $name (StoredBytes names) holds any of $parts: the surroundings the layers, house
    /// numbers and building numbers; the terrain the terrain; the context the buildings and surface; the facts the facts.</summary>
    public static bool Holds(SiteParts parts, string name) => (parts & name switch
    {
        StoredBytes.SurroundingsName => SiteParts.Layers | SiteParts.Addresses | SiteParts.BuildingNumbers,
        StoredBytes.TerrainName => SiteParts.Terrain,
        StoredBytes.ContextName => SiteParts.Buildings | SiteParts.Surface,
        StoredBytes.FactsName => SiteParts.Facts,
        _ => SiteParts.None,
    }) != SiteParts.None;
}

/// <summary>The site's four stored parts as bytes, a version byte first, gzipped.</summary>
// Gzip, as its CRC-32 catches damage; Brotli is no smaller at a speed fit for Revit's thread and has no check.
public static class StoredBytes
{
    /// <summary>The names the model keeps them by (Jega.Revit's BlobStore). Never changed: models keep them.</summary>
    public const string TerrainName = "terrain", ContextName = "context", SurroundingsName = "surroundings", FactsName = "facts";

    /// <summary>The first byte of a terrain: version 1 is the header below and the heights, gzipped.</summary>
    public const byte TerrainVersion = 1;

    /// <summary>The first byte of a JSON part: version 1 is the JSON's length, then the JSON (UTF-8), gzipped.</summary>
    public const byte JsonVersion = 1;

    // Terrain v1: version, x0, y0, step (float64, mm), nx, ny (int32), all little-endian; then, gzipped, the nx × ny heights
    // in 0.1 mm (the CSV's precision), rows from the south, each as its difference from the one before, zigzag 7-bit.
    private const int TerrainHeader = 1 + 3 * 8 + 2 * 4;

    /// <summary>The most a JSON part may be in UTF-8 (a few MB in practice): more is never written, and is read as broken.</summary>
    public const int MaxJsonBytes = 64 << 20;

    /// <summary>The grid as bytes (TerrainVersion).</summary>
    public static byte[] Terrain(TerrainGrid grid)
    {
        using var bytes = new MemoryStream();
        using (var head = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true))
        {
            head.Write(TerrainVersion);
            head.Write(grid.X0);
            head.Write(grid.Y0);
            head.Write(grid.Step);
            head.Write(grid.Nx);
            head.Write(grid.Ny);
        }
        using (var zip = new GZipStream(bytes, CompressionLevel.Optimal, leaveOpen: true))
        using (var w = new BinaryWriter(zip))
        {
            long before = 0;
            for (var j = 0; j < grid.Ny; j++)
            {
                for (var i = 0; i < grid.Nx; i++)
                {
                    var now = TerrainGrid.Tenths(grid[i, j]);
                    var d = now - before;
                    w.Write7BitEncodedInt64((d << 1) ^ (d >> 63));
                    before = now;
                }
            }
        }
        return bytes.ToArray();
    }

    /// <summary>The grid Terrain wrote; anything else, or more than TerrainGrid.MaxCells, throws TerrainGridException.</summary>
    public static TerrainGrid Terrain(IReadOnlyList<byte> stored)
    {
        var data = stored as byte[] ?? [.. stored];
        if (data.Length < TerrainHeader || data[0] != TerrainVersion)
        {
            throw new TerrainGridException(Strings.Grid_Damaged);
        }
        var head = new BinaryReader(new MemoryStream(data, 1, TerrainHeader - 1));
        var (x0, y0, step, nx, ny) = (head.ReadDouble(), head.ReadDouble(), head.ReadDouble(), head.ReadInt32(), head.ReadInt32());
        if (!double.IsFinite(x0) || !double.IsFinite(y0) || !double.IsFinite(step) || step <= 0 || nx < 2 || ny < 2)
        {
            throw new TerrainGridException(Strings.Grid_Damaged);
        }
        if ((long)nx * ny > TerrainGrid.MaxCells)
        {
            throw new TerrainGridException(Fill(Strings.Grid_TooLarge, nx, ny, TerrainGrid.MaxCells));
        }
        var z = new double[ny, nx];
        try
        {
            using var zip = new GZipStream(new MemoryStream(data, TerrainHeader, data.Length - TerrainHeader), CompressionMode.Decompress);
            using var r = new BinaryReader(zip);
            long before = 0;
            for (var j = 0; j < ny; j++)
            {
                for (var i = 0; i < nx; i++)
                {
                    var code = (ulong)r.Read7BitEncodedInt64();
                    before = checked(before + ((long)(code >> 1) ^ -(long)(code & 1)));
                    var mm = before / TerrainGrid.Tenth;
                    if (mm < TerrainGrid.MinZ || mm > TerrainGrid.MaxZ)
                    {
                        throw new InvalidDataException();
                    }
                    z[j, i] = mm;
                }
            }
            if (zip.ReadByte() != -1)
            {
                throw new InvalidDataException();
            }
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or FormatException or OverflowException or IOException)
        {
            throw new TerrainGridException(Strings.Grid_Damaged);
        }
        return TerrainGrid.FromNodes(x0, y0, step, z);
    }

    /// <summary>A JSON part (context, surroundings, facts) as bytes (JsonVersion). Over MaxJsonBytes throws
    /// InvalidOperationException, so the transaction rolls back rather than keep what can't be read again.</summary>
    public static byte[] Json(string json)
    {
        var text = Encoding.UTF8.GetBytes(json);
        if (text.Length > MaxJsonBytes)
        {
            throw new InvalidOperationException(Fill(Strings.Stored_TooLarge, Math.Ceiling(text.Length / 1048576.0), MaxJsonBytes >> 20));
        }
        using var bytes = new MemoryStream();
        bytes.WriteByte(JsonVersion);
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, text.Length);
        bytes.Write(length);
        using (var zip = new GZipStream(bytes, CompressionLevel.Optimal, leaveOpen: true))
        {
            zip.Write(text);
        }
        return bytes.ToArray();
    }

    /// <summary>The JSON that Json wrote; anything else throws StoredDataException.</summary>
    public static string Json(IReadOnlyList<byte> stored)
    {
        // JSON v1: version, the JSON's length in UTF-8 bytes (int32, little-endian), then the JSON gzipped. The length
        // catches a cut-off stream, which .NET's gzip reads to its end without a word.
        var data = stored as byte[] ?? [.. stored];
        var length = data.Length >= 5 ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(1, 4)) : -1;
        if (data.Length < 6 || data[0] != JsonVersion || length < 0 || length > MaxJsonBytes)
        {
            throw new StoredDataException(Strings.Stored_Damaged);
        }
        try
        {
            using var zip = new GZipStream(new MemoryStream(data, 5, data.Length - 5), CompressionMode.Decompress);
            var json = new byte[length];
            zip.ReadExactly(json);
            if (zip.ReadByte() != -1)
            {
                throw new InvalidDataException();
            }
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(json);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
        {
            throw new StoredDataException(Strings.Stored_Damaged, e);
        }
    }

    /// <summary>The stored terrain from its bytes; null when there are none. Throws TerrainGridException when they can't
    /// be read.</summary>
    public static TerrainGrid? ReadTerrain(Kept? kept) => kept?.Bytes is { Count: > 0 } bytes ? Terrain(bytes) : null;

    // $read of a kept part, or false with why it can't be read: one list of what "can't be read" means, so a damaged
    // part gets the same reason in every reader (SiteContext.FromStored, StoredParts).
    internal static bool TryRead<T>(Kept kept, Func<Kept, T> read, out T? value, out string? why)
    {
        try
        {
            (value, why) = (read(kept), null);
            return true;
        }
        catch (Exception e) when (e is FormatException or TerrainGridException or ContextException or System.Text.Json.JsonException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            // Not logged: handed on as $why, which the caller says once.
            (value, why) = (default, e.Message);
            return false;
        }
    }

    /// <summary>A stored JSON part from its bytes; null when there are none. Throws StoredDataException when they can't
    /// be read.</summary>
    public static string? ReadJson(Kept? kept) => kept?.Bytes is { Count: > 0 } bytes ? Json(bytes) : null;
}
