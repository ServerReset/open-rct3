// Scenery Item
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;

namespace OpenCobra.OVL.Files;

/// <summary>
/// A scenery item (SID): the metadata a placed scenery object is built from.
/// </summary>
/// <remarks>
/// The resource is a fixed record of 31 <c>u32</c> words plus string pointers. Word layout used
/// here: 2 size (low half), 4/5 footprint squares, 7-9 position, 10-12 box size, 15 cost, 16
/// refund, 18 type index, 20 visual count, 26 parameter count. Strings: supports at byte 76,
/// visuals array pointer at 84, parameters array at 108, display name at 120.
/// </remarks>
public sealed class SceneryItem {
  public string Name { get; init; } = string.Empty;
  public string DisplayName { get; init; } = string.Empty;
  public int Type { get; init; }
  public int Size { get; init; }
  public (int X, int Y) Squares { get; init; }
  public Vector3 Position { get; init; }
  public Vector3 BoxSize { get; init; }
  public int Cost { get; init; }
  public int Refund { get; init; }
  /// <summary>Support style name, e.g. <c>ts1</c>.</summary>
  public string Supports { get; init; } = string.Empty;
  /// <summary>The visual (SVD) symbols this item can draw with.</summary>
  public List<string> Visuals { get; } = [];
  /// <summary>Behaviour parameters (type and value symbols, e.g. bench seat settings).</summary>
  public List<(string Type, string Value)> Parameters { get; } = [];

  /// <summary>
  /// Reads a scenery item resource from <paramref name="ovl"/>.
  /// </summary>
  public static SceneryItem Read(Ovl ovl, OvlFile file) {
    if (file.Type != FileType.SceneryItem)
      throw new InvalidDataException($"{file} is not a scenery item");
    if (!ovl.TryGetDataPointer(file, out var dataPtr))
      throw new InvalidDataException($"{file} has no data pointer");

    var record = OvlRead.Read(ovl, dataPtr, 124);
    var words = new uint[31];
    for (var i = 0; i < words.Length; i++) words[i] = BitConverter.ToUInt32(record, i * 4);
    float Float(int index) => BitConverter.ToSingle(record, index * 4);
    int Signed(int index) => unchecked((int)words[index]);

    var item = new SceneryItem {
      Name = file.Name,
      DisplayName = OvlRead.String(ovl, dataPtr + 120),
      Type = Convert.ToInt32(words[18]),
      Size = Convert.ToInt32(words[2] & 0xFFFF),
      Squares = (Convert.ToInt32(words[4]), Convert.ToInt32(words[5])),
      Position = new(Float(7), Float(8), Float(9)),
      BoxSize = new(Float(10), Float(11), Float(12)),
      Cost = Signed(15),
      Refund = Signed(16),
      Supports = OvlRead.String(ovl, dataPtr + 76)
    };

    var parameterCount = Math.Min(words[26], 64u);
    var parametersPtr = OvlRead.Pointer(ovl, dataPtr + 108);
    if (parametersPtr != 0) {
      for (var i = 0u; i < parameterCount; i++) {
        var type = OvlRead.String(ovl, parametersPtr + (8 * i));
        var value = OvlRead.String(ovl, parametersPtr + (8 * i) + 4);
        if (type.Length > 0) item.Parameters.Add((type, value));
      }
    }

    var visualCount = Math.Min(words[20], 64u);
    var visualsPtr = OvlRead.Pointer(ovl, dataPtr + 84);
    if (visualsPtr != 0) {
      for (var i = 0u; i < visualCount; i++) {
        var visual = OvlRead.Import(ovl, visualsPtr + (4 * i));
        if (visual.Length > 0) item.Visuals.Add(visual);
      }
    }
    return item;
  }
}
