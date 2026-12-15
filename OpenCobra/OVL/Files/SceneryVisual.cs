// Scenery Visual
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;

namespace OpenCobra.OVL.Files;

/// <summary>
/// One level of detail of a <see cref="SceneryVisual"/>.
/// </summary>
public sealed class VisualLod {
  /// <summary>0 static (SHS), 3 animated (BSH), 4 billboard.</summary>
  public int Type { get; init; }
  public string Name { get; init; } = string.Empty;
  /// <summary>The model symbol, e.g. <c>foodhay:shs</c>, or empty.</summary>
  public string Model { get; init; } = string.Empty;
  public float Distance { get; init; }
  public List<string> Animations { get; } = [];
}

/// <summary>
/// A scenery item visual (SVD): the LOD models and animations a scenery item draws with.
/// </summary>
/// <remarks>
/// Header: flags, sway, brightness, unknown, scale, LOD count, LOD array pointer. Each LOD
/// (72 B): type, name pointer, shs import, 0, bsh import, 0, ftx import, txs import, 6 billboard
/// floats, distance, animation count, 0, animation array pointer.
/// </remarks>
public sealed class SceneryVisual {
  public string Name { get; init; } = string.Empty;
  public uint Flags { get; private init; }
  public float Sway { get; private init; }
  public float Brightness { get; private init; }
  public float Scale { get; private init; }
  public List<VisualLod> Lods { get; } = [];

  /// <summary>
  /// Reads a visual resource from <paramref name="ovl"/>.
  /// </summary>
  public static SceneryVisual Read(Ovl ovl, OvlFile file) {
    if (file.Type != FileType.SceneryItemVisual)
      throw new InvalidDataException($"{file} is not a scenery visual");
    if (!ovl.TryGetDataPointer(file, out var dataPtr))
      throw new InvalidDataException($"{file} has no data pointer");

    var header = OvlRead.Read(ovl, dataPtr, 28);
    var visual = new SceneryVisual {
      Name = file.Name,
      Flags = BitConverter.ToUInt32(header, 0),
      Sway = BitConverter.ToSingle(header, 4),
      Brightness = BitConverter.ToSingle(header, 8),
      Scale = BitConverter.ToSingle(header, 16)
    };
    var lodCount = BitConverter.ToUInt32(header, 20);
    var lodsPtr = OvlRead.Pointer(ovl, dataPtr + 24);
    for (var i = 0u; i < lodCount; i++) {
      var lodPtr = OvlRead.Pointer(ovl, lodsPtr + (4 * i));
      var record = OvlRead.Read(ovl, lodPtr, 72);
      var type = Convert.ToInt32(BitConverter.ToUInt32(record, 0));
      var name = OvlRead.String(ovl, lodPtr + 4);
      var model = FirstImport(ovl, lodPtr + 8, lodPtr + 16, lodPtr + 24);
      // Some archives reference the model by plain name in the name slot instead of
      // an import; the LOD kind says what it is (0 static, 3 animated, 4 billboard).
      if (model.Length == 0 && name.Length > 0)
        model = type switch { 0 => $"{name}:shs", 3 => $"{name}:bsh", _ => string.Empty };
      var lod = new VisualLod {
        Type = type,
        Name = name,
        Model = model,
        Distance = BitConverter.ToSingle(record, 56)
      };
      var animationCount = BitConverter.ToUInt32(record, 60);
      var animationsPtr = BitConverter.ToUInt32(record, 68);
      if (animationCount > 0 && animationsPtr != 0) {
        for (var a = 0u; a < animationCount; a++) {
          var slot = OvlRead.Pointer(ovl, animationsPtr + (4 * a));
          var animation = OvlRead.Import(ovl, slot);
          if (animation.Length == 0) animation = OvlRead.Import(ovl, animationsPtr + (4 * a));
          if (animation.Length > 0) lod.Animations.Add(animation);
        }
      }
      visual.Lods.Add(lod);
    }
    return visual;
  }

  private static string FirstImport(Ovl ovl, params uint[] sites) {
    foreach (var site in sites) {
      var import = OvlRead.Import(ovl, site);
      if (import.Length > 0) return import;
    }
    return string.Empty;
  }
}

/// <summary>
/// Shared primitive reads for OVL structure parsers.
/// </summary>
internal static class OvlRead {
  internal static byte[] Read(Ovl ovl, uint address, int length) =>
    ovl.TryReadBytes(address, length, out var data)
      ? data
      : throw new InvalidDataException($"Could not read {length} bytes at {address}");

  /// <summary>The relocated pointer stored at <paramref name="address"/>, or 0.</summary>
  internal static uint Pointer(Ovl ovl, uint address) =>
    ovl.TryGetRelocationSource(address, out var raw) ? raw : 0;

  /// <summary>The string referenced from <paramref name="address"/>, or empty.</summary>
  internal static string String(Ovl ovl, uint address) {
    if (!ovl.TryGetRelocationSource(address, out var raw)) return string.Empty;
    return ovl.TryResolveString(raw, out var value) ? value : string.Empty;
  }

  /// <summary>The import symbol name referenced from <paramref name="site"/>, or empty.</summary>
  internal static string Import(Ovl ovl, uint site) =>
    ovl.TryGetSymbolName(site, out var name) ? name : string.Empty;
}
