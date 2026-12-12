// Shape
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;

namespace OpenCobra.OVL.Files;

/// <summary>
/// One textured sub-mesh of a <see cref="Shape"/>.
/// </summary>
public sealed class SubMesh {
  /// <summary>Texture symbol, e.g. <c>marble:ftx</c>, or empty when untextured.</summary>
  public string Texture { get; init; } = string.Empty;
  /// <summary>Texture style symbol, e.g. <c>SIOpaqueSpecular100:txs</c>.</summary>
  public string Style { get; init; } = string.Empty;
  public int Transparency { get; init; }
  /// <summary>1 = double sided, 3 = single sided.</summary>
  public int Sides { get; init; }
  public Vector3[] Positions { get; init; } = [];
  public Vector3[] Normals { get; init; } = [];
  public Vector2[] TexCoords { get; init; } = [];
  /// <summary>Per-vertex RGBA colours.</summary>
  public byte[] Colors { get; init; } = [];
  public uint[] Indices { get; init; } = [];
}

/// <summary>
/// A static (SHS) or bone (BSH) shape: the renderable geometry of scenery, rides and cars.
/// </summary>
/// <remarks>
/// <para>Header (both kinds): bbox min xyz, bbox max xyz, two mesh counts, then a pointer to the
/// sub-mesh array. Each sub-mesh record (40 B): support, ftx import, txs import, transparency,
/// texture flags, sides, vertex count, index count, vertex data pointer, index data pointer.</para>
/// <para>Vertices are 36 B for SHS (<c>pos3, normal3, BGRA colour, uv</c>) and 44 B for BSH
/// (<c>pos3, normal3, bone[4] u8, weight[4] u8, BGRA colour, uv</c>). Indices are u16 or u32; the
/// width is detected by requiring every index to be in range and preferring the fewest
/// degenerate triangles.</para>
/// </remarks>
public sealed class Shape {
  public string Name { get; init; } = string.Empty;
  public bool IsBoneShape { get; init; }
  public Vector3 BoundsMin { get; init; }
  public Vector3 BoundsMax { get; init; }
  public List<SubMesh> Meshes { get; } = [];

  private const int ShsVertexSize = 36;
  private const int BshVertexSize = 44;

  /// <summary>
  /// Reads a shape resource from <paramref name="ovl"/>.
  /// </summary>
  public static Shape Read(Ovl ovl, OvlFile file) {
    if (file.Type is not (FileType.StaticShape or FileType.BoneShape))
      throw new InvalidDataException($"{file} is not a shape");
    if (!ovl.TryGetDataPointer(file, out var dataPtr))
      throw new InvalidDataException($"{file} has no data pointer");

    var isBone = file.Type == FileType.BoneShape;
    var header = ReadBytes(ovl, dataPtr, 40);
    var shape = new Shape {
      Name = file.Name,
      IsBoneShape = isBone,
      BoundsMin = new(F32(header, 0), F32(header, 4), F32(header, 8)),
      BoundsMax = new(F32(header, 12), F32(header, 16), F32(header, 20))
    };

    var meshCount = U32(header, 36);
    var meshesPtr = Pointer(ovl, dataPtr + 40);
    var vertexSize = isBone ? BshVertexSize : ShsVertexSize;
    for (var i = 0u; i < meshCount; i++) {
      var record = Pointer(ovl, meshesPtr + (4 * i));
      var rec = ReadBytes(ovl, record, 40);
      var transparency = ToInt(U32(rec, 12));
      var sides = ToInt(U32(rec, 20));
      var vertexCount = U32(rec, 24);
      var indexCount = U32(rec, 28);
      var vertexPtr = Relocated(ovl, record + 32);
      var indexPtr = Relocated(ovl, record + 36);
      if (vertexCount > 1_000_000 || indexCount > 3_000_000)
        throw new InvalidDataException($"{file.Name} mesh {i}: implausible counts {vertexCount}/{indexCount}");

      var positions = new Vector3[vertexCount];
      var normals = new Vector3[vertexCount];
      var texCoords = new Vector2[vertexCount];
      var colors = new byte[vertexCount * 4];
      var vertices = vertexCount > 0 ? ReadBytes(ovl, vertexPtr, ToInt(vertexCount) * vertexSize) : [];
      var colorOffset = isBone ? 32 : 24;
      var uvOffset = isBone ? 36 : 28;
      for (var v = 0; v < vertexCount; v++) {
        var o = v * vertexSize;
        positions[v] = new(F32(vertices, o), F32(vertices, o + 4), F32(vertices, o + 8));
        normals[v] = new(F32(vertices, o + 12), F32(vertices, o + 16), F32(vertices, o + 20));
        var c = o + colorOffset;
        // Shapes store BGRA.
        colors[v * 4] = vertices[c + 2];
        colors[(v * 4) + 1] = vertices[c + 1];
        colors[(v * 4) + 2] = vertices[c];
        colors[(v * 4) + 3] = vertices[c + 3];
        texCoords[v] = new(F32(vertices, o + uvOffset), F32(vertices, o + uvOffset + 4));
      }

      shape.Meshes.Add(new SubMesh {
        Texture = Import(ovl, record + 4),
        Style = Import(ovl, record + 8),
        Transparency = transparency,
        Sides = sides,
        Positions = positions,
        Normals = normals,
        TexCoords = texCoords,
        Colors = colors,
        Indices = indexCount > 0 ? ReadIndices(ovl, indexPtr, indexCount, vertexCount) : []
      });
    }
    return shape;
  }

  // u16 or u32 indices. Both widths can look "in range" (u32 read as u16 interleaves zeros), so
  // among the widths whose maximum is below the vertex count, the fewest degenerate triangles wins.
  private static uint[] ReadIndices(Ovl ovl, uint address, uint count, uint vertexCount) {
    if (!ovl.TryResolveRelocation(address, out var block, out var offset))
      throw new InvalidDataException($"Could not resolve index data at {address}");
    var available = block.Length - Convert.ToInt32(offset);
    (int Degenerate, uint[] Data)? best = null;
    foreach (var width in (ReadOnlySpan<int>)[2, 4]) {
      if (available < width * Convert.ToInt64(count)) continue;
      var indices = new uint[count];
      var fits = true;
      for (var i = 0; i < count; i++) {
        var value = width == 2
          ? BitConverter.ToUInt16(block, Convert.ToInt32(offset) + (i * 2))
          : BitConverter.ToUInt32(block, Convert.ToInt32(offset) + (i * 4));
        if (value >= vertexCount) {
          fits = false;
          break;
        }
        indices[i] = value;
      }
      if (!fits) continue;
      var degenerate = 0;
      for (var t = 0; t + 2 < indices.Length; t += 3) {
        if (indices[t] == indices[t + 1] || indices[t + 1] == indices[t + 2] || indices[t] == indices[t + 2])
          degenerate++;
      }
      if (best == null || degenerate < best.Value.Degenerate) best = (degenerate, indices);
    }
    return best?.Data ?? throw new InvalidDataException($"Indices at {address} do not fit {vertexCount} vertices");
  }

  private static byte[] ReadBytes(Ovl ovl, uint address, int length) =>
    ovl.TryReadBytes(address, length, out var data)
      ? data
      : throw new InvalidDataException($"Could not read {length} bytes at {address}");

  // The relocated pointer stored at the given location, or the raw value when not relocated.
  private static uint Relocated(Ovl ovl, uint address) =>
    ovl.TryGetRelocationSource(address, out var raw) ? raw : 0;

  private static uint Pointer(Ovl ovl, uint address) => Relocated(ovl, address);

  private static string Import(Ovl ovl, uint site) =>
    ovl.TryGetSymbolName(site, out var name) ? name : string.Empty;

  private static uint U32(byte[] data, int offset) => BitConverter.ToUInt32(data, offset);
  private static float F32(byte[] data, int offset) => BitConverter.ToSingle(data, offset);
  private static int ToInt(uint value) => Convert.ToInt32(value);
}
